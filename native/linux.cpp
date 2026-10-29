#include "common.h"
#include <gtk/gtk.h>
#include <gtk/gtkx.h>
#include <gdk/gdkx.h>
#include <webkit2/webkit2.h>
#include <memory>
#include <thread>
#include <chrono>
#include <cstdint>

namespace {
struct Browser {
    GtkWidget* window = nullptr;
    WebKitWebView* view = nullptr;
    WebKitUserContentManager* manager = nullptr;
    wb_callback callback;
    void* context;
    bool alive = true;
    bool open = true;
    bool failed_navigation = false;

    void emit(int kind, const char* text = "") const {
        if (alive) callback(context, kind, text);
    }
};
using Owner = std::shared_ptr<Browser>;
Browser& browser(void* value) { return **static_cast<Owner*>(value); }

void script_finished(GObject* source, GAsyncResult* result, gpointer data) {
    std::unique_ptr<Owner> owner(static_cast<Owner*>(data));
    GError* error = nullptr;
    JSCValue* value = webkit_web_view_evaluate_javascript_finish(WEBKIT_WEB_VIEW(source), result, &error);
    if (error) {
        (*owner)->emit(3, error->message);
        g_error_free(error);
    }
    if (value) g_object_unref(value);
}
}

WB_EXPORT void* WB_CALL wb_create(void* parent, const char* title, int width, int height,
    int developer_tools, const char* user_data, wb_callback callback, void* context) {
    if (parent && !gdk_display_get_default()) gdk_set_allowed_backends("x11");
    if (!gtk_init_check(nullptr, nullptr)) { fail("GTK initialization failed. A graphical display is required."); return nullptr; }
    if (parent && !GDK_IS_X11_DISPLAY(gdk_display_get_default())) {
        fail("Avalonia embedding requires an X11 display; Wayland embedding is not supported.");
        return nullptr;
    }
    auto state = std::make_shared<Browser>();
    state->callback = callback;
    state->context = context;
    auto* data_manager = webkit_website_data_manager_new(
        "base-data-directory", user_data, "base-cache-directory", user_data, nullptr);
    auto* web_context = webkit_web_context_new_with_website_data_manager(data_manager);
    g_object_unref(data_manager);
    state->manager = webkit_user_content_manager_new();
    g_signal_connect(state->manager, "script-message-received::external",
        G_CALLBACK(+[](WebKitUserContentManager*, WebKitJavascriptResult* result, gpointer data) {
            auto* state = static_cast<Browser*>(data);
            JSCValue* value = webkit_javascript_result_get_js_value(result);
            if (!jsc_value_is_string(value)) { state->emit(3, "JavaScript messages must be strings."); return; }
            char* text = jsc_value_to_string(value);
            state->emit(2, text);
            g_free(text);
        }), state.get());
    if (!webkit_user_content_manager_register_script_message_handler(state->manager, "external")) {
        g_object_unref(state->manager);
        g_object_unref(web_context);
        fail("Could not register the WebKitGTK messaging bridge.");
        return nullptr;
    }
    auto* script = webkit_user_script_new(
        "window.external = window.external || {};"
        "window.external.sendMessage = message => window.webkit.messageHandlers.external.postMessage(JSON.stringify(String(message)));",
        WEBKIT_USER_CONTENT_INJECT_TOP_FRAME, WEBKIT_USER_SCRIPT_INJECT_AT_DOCUMENT_START, nullptr, nullptr);
    webkit_user_content_manager_add_script(state->manager, script);
    webkit_user_script_unref(script);
    state->view = WEBKIT_WEB_VIEW(g_object_new(WEBKIT_TYPE_WEB_VIEW,
        "web-context", web_context, "user-content-manager", state->manager, nullptr));
    g_object_unref(web_context);
    webkit_settings_set_enable_developer_extras(webkit_web_view_get_settings(state->view), developer_tools != 0);
    state->window = parent ? gtk_plug_new(static_cast<Window>(reinterpret_cast<uintptr_t>(parent)))
                           : gtk_window_new(GTK_WINDOW_TOPLEVEL);
    gtk_window_set_title(GTK_WINDOW(state->window), title);
    gtk_window_set_default_size(GTK_WINDOW(state->window), width, height);
    gtk_container_add(GTK_CONTAINER(state->window), GTK_WIDGET(state->view));
    g_object_ref(state->view);
    g_signal_connect(state->window, "destroy", G_CALLBACK(+[](GtkWidget*, gpointer data) {
        auto* state = static_cast<Browser*>(data);
        state->open = false;
        state->window = nullptr;
        state->emit(4);
    }), state.get());
    g_signal_connect(state->view, "load-changed",
        G_CALLBACK(+[](WebKitWebView* view, WebKitLoadEvent event, gpointer data) {
            auto* state = static_cast<Browser*>(data);
            if (event == WEBKIT_LOAD_STARTED) state->failed_navigation = false;
            if (event == WEBKIT_LOAD_FINISHED && !state->failed_navigation) {
                const char* uri = webkit_web_view_get_uri(view);
                state->emit(1, uri ? uri : "about:blank");
            }
        }), state.get());
    g_signal_connect(state->view, "load-failed",
        G_CALLBACK(+[](WebKitWebView*, WebKitLoadEvent, const gchar*, GError* error, gpointer data) -> gboolean {
            auto* state = static_cast<Browser*>(data);
            state->failed_navigation = true;
            state->emit(3, error->message);
            return TRUE;
        }), state.get());
    g_signal_connect(state->view, "web-process-terminated",
        G_CALLBACK(+[](WebKitWebView*, WebKitWebProcessTerminationReason reason, gpointer data) {
            auto* state = static_cast<Browser*>(data);
            state->emit(3, ("WebKit web process terminated (reason " + std::to_string(reason) + ").").c_str());
        }), state.get());
    gtk_widget_show_all(state->window);
    return new Owner(std::move(state));
}

WB_EXPORT void* WB_CALL wb_handle(void* value) {
    auto& state = browser(value);
    if (!state.window) return nullptr;
    auto* window = gtk_widget_get_window(state.window);
    if (!GDK_IS_X11_WINDOW(window)) return nullptr;
    return reinterpret_cast<void*>(static_cast<uintptr_t>(gdk_x11_window_get_xid(window)));
}

WB_EXPORT int WB_CALL wb_is_open(void* value) { return browser(value).open; }
WB_EXPORT int WB_CALL wb_navigate(void* value, const char* content, int is_html) {
    auto& state = browser(value);
    if (!state.open) return fail("The browser is closed.");
    if (is_html) webkit_web_view_load_html(state.view, content, "about:blank");
    else webkit_web_view_load_uri(state.view, content);
    return 1;
}

WB_EXPORT int WB_CALL wb_execute(void* value, const char* script) {
    auto& owner = *static_cast<Owner*>(value);
    if (!owner->open) return fail("The browser is closed.");
    webkit_web_view_evaluate_javascript(owner->view, script, -1, nullptr, nullptr,
        nullptr, script_finished, new Owner(owner));
    return 1;
}

WB_EXPORT int WB_CALL wb_poll(void*, int wait) {
    for (int i = 0; i < 128 && g_main_context_pending(nullptr); ++i)
        g_main_context_iteration(nullptr, FALSE);
    if (wait) std::this_thread::sleep_for(std::chrono::milliseconds(8));
    return 1;
}

WB_EXPORT void WB_CALL wb_close(void* value) {
    if (browser(value).window) gtk_widget_destroy(browser(value).window);
}

WB_EXPORT void WB_CALL wb_destroy(void* value) {
    auto& state = browser(value);
    state.alive = false;
    g_signal_handlers_disconnect_by_data(state.view, &state);
    g_signal_handlers_disconnect_by_data(state.manager, &state);
    webkit_user_content_manager_unregister_script_message_handler(state.manager, "external");
    wb_close(value);
    g_object_unref(state.view);
    g_object_unref(state.manager);
    delete static_cast<Owner*>(value);
}
