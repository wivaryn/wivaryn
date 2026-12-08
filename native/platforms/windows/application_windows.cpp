#include "application_windows.h"
#include "windows_strings.h"
#include <shlwapi.h>

using Microsoft::WRL::Callback;
using Microsoft::WRL::ComPtr;

bool LocalApp::contains(const std::wstring& uri) const {
    return uri.compare(0, origin.size(), origin) == 0;
}

void LocalApp::invalidate() {
    authorized = false;
    ++epoch;
    emit(6, std::to_string(epoch));
}

bool LocalApp::receive(ICoreWebView2WebMessageReceivedEventArgs* args, const std::wstring& message) {
    constexpr wchar_t prefix[] = L"wd-app-v1:";
    if (message.compare(0, 10, prefix) != 0) return false;
    LPWSTR source = nullptr;
    const HRESULT hr = args->get_Source(&source);
    const bool allowed = SUCCEEDED(hr) && source && installed && authorized && contains(source);
    CoTaskMemFree(source);
    if (!allowed) emit(7, "command: source is not an authorized application document");
    else if (message.size() > 65536 + 10) emit(3, "Application request exceeds 64 KiB.");
    else {
        const auto text = utf8(message.substr(10).c_str());
        if (text.size() > 65536) emit(3, "Application request exceeds 64 KiB.");
        else emit(5, text);
    }
    return true;
}

HRESULT LocalApp::install(ICoreWebView2* view) {
    const auto weak = weak_from_this();
    EventRegistrationToken token{};
    HRESULT hr = view->add_NavigationStarting(
        Callback<ICoreWebView2NavigationStartingEventHandler>(
            [weak](ICoreWebView2*, ICoreWebView2NavigationStartingEventArgs* args) -> HRESULT {
                if (auto app = weak.lock()) {
                    LPWSTR uri = nullptr;
                    const HRESULT result = args->get_Uri(&uri);
                    const bool allowed = SUCCEEDED(result) && uri && app->contains(uri);
                    CoTaskMemFree(uri);
                    if (!allowed) {
                        args->put_Cancel(TRUE);
                        app->emit(7, "navigation: destination is outside the application origin");
                    } else app->invalidate();
                }
                return S_OK;
            }).Get(), &token);
    if (FAILED(hr)) return hr;
    hr = view->add_FrameNavigationStarting(Callback<ICoreWebView2NavigationStartingEventHandler>(
        [weak](ICoreWebView2*, ICoreWebView2NavigationStartingEventArgs* args) -> HRESULT {
            args->put_Cancel(TRUE);
            if (auto app = weak.lock()) app->emit(7, "frame_navigation: denied by local application policy");
            return S_OK;
        }).Get(), &token);
    if (FAILED(hr)) return hr;
    hr = view->add_ContentLoading(Callback<ICoreWebView2ContentLoadingEventHandler>(
        [weak](ICoreWebView2*, ICoreWebView2ContentLoadingEventArgs* args) -> HRESULT {
            if (auto app = weak.lock()) {
                BOOL error_page = TRUE;
                args->get_IsErrorPage(&error_page);
                app->authorized = !error_page && app->installed;
            }
            return S_OK;
        }).Get(), &token);
    if (FAILED(hr)) return hr;
    hr = view->add_NewWindowRequested(Callback<ICoreWebView2NewWindowRequestedEventHandler>(
        [weak](ICoreWebView2*, ICoreWebView2NewWindowRequestedEventArgs* args) -> HRESULT {
            args->put_Handled(TRUE);
            if (auto app = weak.lock()) app->emit(7, "new_window: denied by local application policy");
            return S_OK;
        }).Get(), &token);
    if (FAILED(hr)) return hr;
    hr = view->add_PermissionRequested(Callback<ICoreWebView2PermissionRequestedEventHandler>(
        [weak](ICoreWebView2*, ICoreWebView2PermissionRequestedEventArgs* args) -> HRESULT {
            args->put_State(COREWEBVIEW2_PERMISSION_STATE_DENY);
            if (auto app = weak.lock()) app->emit(7, "permission: denied by local application policy");
            return S_OK;
        }).Get(), &token);
    if (FAILED(hr)) return hr;
    ComPtr<ICoreWebView2_4> downloads;
    hr = view->QueryInterface(IID_PPV_ARGS(&downloads));
    if (FAILED(hr)) return hr;
    hr = downloads->add_DownloadStarting(Callback<ICoreWebView2DownloadStartingEventHandler>(
        [weak](ICoreWebView2*, ICoreWebView2DownloadStartingEventArgs* args) -> HRESULT {
            args->put_Cancel(TRUE);
            args->put_Handled(TRUE);
            if (auto app = weak.lock()) app->emit(7, "download: denied by local application policy");
            return S_OK;
        }).Get(), &token);
    if (FAILED(hr)) return hr;
    hr = view->AddWebResourceRequestedFilter(L"*", COREWEBVIEW2_WEB_RESOURCE_CONTEXT_ALL);
    if (FAILED(hr)) return hr;
    hr = view->add_WebResourceRequested(Callback<ICoreWebView2WebResourceRequestedEventHandler>(
        [weak](ICoreWebView2* view, ICoreWebView2WebResourceRequestedEventArgs* args) -> HRESULT {
            auto app = weak.lock();
            if (!app) return E_ABORT;
            ComPtr<ICoreWebView2WebResourceResponse> denied;
            HRESULT fallback = app->environment->CreateWebResourceResponse(nullptr, 403, L"Forbidden",
                L"Cache-Control: no-store\r\nContent-Type: text/plain\r\n", &denied);
            if (SUCCEEDED(fallback)) fallback = args->put_Response(denied.Get());
            if (FAILED(fallback)) {
                app->invalidate();
                view->Stop();
                app->emit(3, hresult("Deny application resource request", fallback));
                return fallback;
            }
            const auto respond = [&]() -> HRESULT {
                ComPtr<ICoreWebView2WebResourceRequest> request;
                HRESULT result = args->get_Request(&request);
                if (FAILED(result)) return result;
                LPWSTR uri = nullptr;
                LPWSTR method = nullptr;
                result = request->get_Uri(&uri);
                if (SUCCEEDED(result)) result = request->get_Method(&method);
                std::wstring address = uri ? uri : L"";
                std::wstring verb = method ? method : L"";
                CoTaskMemFree(uri);
                CoTaskMemFree(method);
                if (FAILED(result)) return result;
                int status = 403;
                std::wstring mime = L"text/plain; charset=utf-8";
                const AppResource* asset = nullptr;
                if (app->contains(address)) {
                    if (verb != L"GET" && verb != L"HEAD") status = 405;
                    else {
                        const auto path = address.substr(app->origin.size() - 1);
                        const auto normalized = path.substr(0, path.find_first_of(L"?#"));
                        auto found = app->resources.find(normalized);
                        if (found == app->resources.end()) status = 404;
                        else { status = 200; asset = &found->second; mime = asset->content_type; }
                    }
                }
                ComPtr<IStream> stream;
                if (asset && verb != L"HEAD" && !asset->bytes.empty()) {
                    stream.Attach(SHCreateMemStream(asset->bytes.data(), static_cast<UINT>(asset->bytes.size())));
                    if (!stream) return E_OUTOFMEMORY;
                }
                const std::wstring headers = L"Content-Type: " + mime
                    + L"\r\nContent-Length: " + std::to_wstring(asset ? asset->bytes.size() : 0)
                    + L"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff"
                      L"\r\nContent-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self'; "
                      L"connect-src 'self'; img-src 'self'; object-src 'none'; frame-src 'none'; "
                      L"base-uri 'none'; form-action 'none'; frame-ancestors 'none'\r\n";
                ComPtr<ICoreWebView2WebResourceResponse> response;
                result = app->environment->CreateWebResourceResponse(stream.Get(), status,
                    status == 200 ? L"OK" : status == 404 ? L"Not Found" :
                    status == 405 ? L"Method Not Allowed" : L"Forbidden", headers.c_str(), &response);
                if (FAILED(result)) return result;
                return args->put_Response(response.Get());
            };
            const HRESULT result = respond();
            if (FAILED(result)) app->emit(3, hresult("Serve application resource", result));
            return result;
        }).Get(), &token);
    if (SUCCEEDED(hr)) installed = true;
    return hr;
}
