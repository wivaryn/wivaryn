#include "common.h"
#include "windows_strings.h"
#include <windows.h>
#include <wrl.h>
#include <WebView2.h>
#include <memory>
#include <utility>

using Microsoft::WRL::Callback;
using Microsoft::WRL::ComPtr;

namespace {
struct Browser {
    HWND window = nullptr;
    ComPtr<ICoreWebView2Controller> controller;
    ComPtr<ICoreWebView2> view;
    wb_callback callback = nullptr;
    void* context = nullptr;
    bool alive = true;
    bool ready = false;
    bool developer_tools = false;
    bool has_navigation = false;
    bool html = false;
    std::wstring pending;

    void emit(int kind, const std::string& text = {}) const {
        if (alive && callback) callback(context, kind, text.c_str());
    }

    void resize() const {
        if (controller && window) {
            RECT bounds{};
            GetClientRect(window, &bounds);
            controller->put_Bounds(bounds);
        }
    }

    HRESULT navigate() {
        return html ? view->NavigateToString(pending.c_str()) : view->Navigate(pending.c_str());
    }
};

using Owner = std::shared_ptr<Browser>;
Browser& browser(void* value) { return **static_cast<Owner*>(value); }

LRESULT CALLBACK window_proc(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    auto* state = reinterpret_cast<Browser*>(GetWindowLongPtrW(window, GWLP_USERDATA));
    if (message == WM_NCCREATE) {
        state = static_cast<Browser*>(reinterpret_cast<CREATESTRUCTW*>(lparam)->lpCreateParams);
        SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(state));
    }
    if (state) {
        if (message == WM_SIZE) state->resize();
        if (message == WM_SETFOCUS && state->controller)
            state->controller->MoveFocus(COREWEBVIEW2_MOVE_FOCUS_REASON_PROGRAMMATIC);
        if (message == WM_DESTROY) {
            state->window = nullptr;
            state->ready = false;
            if (state->controller) state->controller->Close();
            state->view.Reset();
            state->controller.Reset();
        }
        if (message == WM_NCDESTROY) {
            state->window = nullptr;
            SetWindowLongPtrW(window, GWLP_USERDATA, 0);
            state->emit(4);
        }
    }
    return DefWindowProcW(window, message, wparam, lparam);
}

void initialize_controller(const Owner& state, ICoreWebView2Controller* controller) {
    state->controller = controller;
    HRESULT hr = controller->get_CoreWebView2(&state->view);
    if (FAILED(hr)) { state->emit(3, hresult("get_CoreWebView2", hr)); return; }
    state->resize();
    controller->put_IsVisible(TRUE);
    ComPtr<ICoreWebView2Settings> settings;
    hr = state->view->get_Settings(&settings);
    if (FAILED(hr)) { state->emit(3, hresult("get_Settings", hr)); return; }
    hr = settings->put_AreDevToolsEnabled(state->developer_tools);
    if (FAILED(hr)) { state->emit(3, hresult("Configure developer tools", hr)); return; }

    std::weak_ptr<Browser> weak = state;
    EventRegistrationToken token{};
    hr = state->view->add_WebMessageReceived(
        Callback<ICoreWebView2WebMessageReceivedEventHandler>(
            [weak](ICoreWebView2*, ICoreWebView2WebMessageReceivedEventArgs* args) -> HRESULT {
                if (auto state = weak.lock(); state && state->alive) {
                    LPWSTR message = nullptr;
                    const HRESULT result = args->TryGetWebMessageAsString(&message);
                    if (SUCCEEDED(result)) state->emit(2, utf8(message));
                    else state->emit(3, "JavaScript messages must be strings.");
                    CoTaskMemFree(message);
                }
                return S_OK;
            }).Get(), &token);
    if (FAILED(hr)) { state->emit(3, hresult("Register message handler", hr)); return; }

    hr = state->view->add_NavigationCompleted(
        Callback<ICoreWebView2NavigationCompletedEventHandler>(
            [weak](ICoreWebView2* view, ICoreWebView2NavigationCompletedEventArgs* args) -> HRESULT {
                if (auto state = weak.lock(); state && state->alive) {
                    BOOL success = FALSE;
                    args->get_IsSuccess(&success);
                    if (success) {
                        LPWSTR source = nullptr;
                        const HRESULT result = view->get_Source(&source);
                        if (SUCCEEDED(result)) state->emit(1, utf8(source));
                        else state->emit(3, hresult("Get navigation URL", result));
                        CoTaskMemFree(source);
                    } else {
                        COREWEBVIEW2_WEB_ERROR_STATUS status{};
                        args->get_WebErrorStatus(&status);
                        state->emit(3, "Navigation failed (WebView2 status " + std::to_string(status) + ").");
                    }
                }
                return S_OK;
            }).Get(), &token);
    if (FAILED(hr)) { state->emit(3, hresult("Register navigation handler", hr)); return; }

    hr = state->view->AddScriptToExecuteOnDocumentCreated(
        L"window.external = window.external || {};"
        L"window.external.sendMessage = message => window.chrome.webview.postMessage(JSON.stringify(String(message)));",
        Callback<ICoreWebView2AddScriptToExecuteOnDocumentCreatedCompletedHandler>(
            [weak](HRESULT result, LPCWSTR) -> HRESULT {
                if (auto state = weak.lock(); state && state->alive && state->window) {
                    if (FAILED(result)) state->emit(3, hresult("Install messaging bridge", result));
                    else {
                        state->ready = true;
                        if (state->has_navigation) {
                            const HRESULT navigation = state->navigate();
                            if (FAILED(navigation)) state->emit(3, hresult("Navigate", navigation));
                        }
                    }
                }
                return S_OK;
            }).Get());
    if (FAILED(hr)) state->emit(3, hresult("Install messaging bridge", hr));
}
}

WB_EXPORT void* WB_CALL wb_create(void* parent, const char* title, int width, int height,
    int developer_tools, const char* user_data, wb_callback callback, void* context) {
    const HRESULT ole = OleInitialize(nullptr);
    if (FAILED(ole)) { fail(hresult("OleInitialize (STA required)", ole)); return nullptr; }
    static const ATOM window_class = [] {
        WNDCLASSW type{};
        type.hInstance = GetModuleHandleW(nullptr);
        type.lpfnWndProc = window_proc;
        type.lpszClassName = L"WPFDevelopersWebBrowserHost";
        type.hCursor = LoadCursorW(nullptr, IDC_ARROW);
        return RegisterClassW(&type);
    }();
    if (!window_class) {
        fail("Could not register the browser window class.");
        OleUninitialize();
        return nullptr;
    }
    auto state = std::make_shared<Browser>();
    state->callback = callback;
    state->context = context;
    state->developer_tools = developer_tools != 0;
    const DWORD style = parent ? WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS : WS_OVERLAPPEDWINDOW;
    state->window = CreateWindowExW(0, MAKEINTATOM(window_class), wide(title).c_str(), style,
        CW_USEDEFAULT, CW_USEDEFAULT, width, height, static_cast<HWND>(parent), nullptr,
        GetModuleHandleW(nullptr), state.get());
    if (!state->window) {
        fail("Could not create the browser HWND.");
        OleUninitialize();
        return nullptr;
    }
    const HRESULT hr = CreateCoreWebView2EnvironmentWithOptions(nullptr, wide(user_data).c_str(), nullptr,
        Callback<ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler>(
            [state](HRESULT result, ICoreWebView2Environment* environment) -> HRESULT {
                if (!state->alive || !state->window) return S_OK;
                if (FAILED(result) || !environment) {
                    state->emit(3, hresult("Create WebView2 environment; install the WebView2 Runtime", result));
                    return S_OK;
                }
                const HRESULT hr = environment->CreateCoreWebView2Controller(state->window,
                    Callback<ICoreWebView2CreateCoreWebView2ControllerCompletedHandler>(
                        [state](HRESULT result, ICoreWebView2Controller* controller) -> HRESULT {
                            if (!state->alive || !state->window) {
                                if (controller) controller->Close();
                                return S_OK;
                            }
                            if (FAILED(result) || !controller)
                                state->emit(3, hresult("Create WebView2 controller", result));
                            else initialize_controller(state, controller);
                            return S_OK;
                        }).Get());
                if (FAILED(hr)) state->emit(3, hresult("Create WebView2 controller", hr));
                return S_OK;
            }).Get());
    if (FAILED(hr)) {
        state->alive = false;
        DestroyWindow(state->window);
        fail(hresult("Create WebView2 environment; install the WebView2 Runtime", hr));
        OleUninitialize();
        return nullptr;
    }
    ShowWindow(state->window, SW_SHOW);
    return new Owner(std::move(state));
}

WB_EXPORT void* WB_CALL wb_handle(void* value) { return browser(value).window; }
WB_EXPORT int WB_CALL wb_is_open(void* value) { return browser(value).window != nullptr; }

WB_EXPORT int WB_CALL wb_navigate(void* value, const char* content, int is_html) {
    auto& state = browser(value);
    if (!state.window) return fail("The browser is closed.");
    state.pending = wide(content);
    state.html = is_html != 0;
    state.has_navigation = true;
    if (!state.ready) return 1;
    const HRESULT hr = state.navigate();
    return SUCCEEDED(hr) ? 1 : fail(hresult("Navigate", hr));
}

WB_EXPORT int WB_CALL wb_execute(void* value, const char* script) {
    auto& owner = *static_cast<Owner*>(value);
    if (!owner->ready || !owner->window) return fail("The WebView is not ready. Wait for NavigationCompleted.");
    std::weak_ptr<Browser> weak = owner;
    const HRESULT hr = owner->view->ExecuteScript(wide(script).c_str(),
        Callback<ICoreWebView2ExecuteScriptCompletedHandler>(
            [weak](HRESULT result, LPCWSTR) -> HRESULT {
                if (auto state = weak.lock(); state && FAILED(result))
                    state->emit(3, hresult("Execute JavaScript", result));
                return S_OK;
            }).Get());
    return SUCCEEDED(hr) ? 1 : fail(hresult("Execute JavaScript", hr));
}

WB_EXPORT int WB_CALL wb_poll(void*, int wait) {
    if (wait) MsgWaitForMultipleObjectsEx(0, nullptr, 16, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
    MSG message{};
    for (int i = 0; i < 128 && PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE); ++i) {
        if (message.message == WM_QUIT) {
            PostQuitMessage(static_cast<int>(message.wParam));
            return fail("The host application message loop has quit.");
        }
        TranslateMessage(&message);
        DispatchMessageW(&message);
    }
    return 1;
}

WB_EXPORT void WB_CALL wb_close(void* value) {
    if (browser(value).window) DestroyWindow(browser(value).window);
}

WB_EXPORT void WB_CALL wb_destroy(void* value) {
    auto& state = browser(value);
    state.alive = false;
    wb_close(value);
    delete static_cast<Owner*>(value);
    OleUninitialize();
}
