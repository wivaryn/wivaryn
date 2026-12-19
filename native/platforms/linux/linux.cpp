#include "common.h"
#include "selection_script.h"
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
    GtkApplication* application = nullptr;
    GtkWidget* window = nullptr;
    WebKitWebView* view = nullptr;
    WebKitUserContentManager* manager = nullptr;
    wb_callback callback;
    void* context;
    bool alive = true;
    bool open = true;
    bool failed_navigation = false;
    bool default_context_menu = true;
    bool open_external_links = false;
    bool embedded = false;
    bool notify_close = false;

    ~Browser() {
        if (application) g_object_unref(application);
    }

    void emit(int kind, const char* text = "") const {
        if (alive) callback(context, kind, text);
    }
};
using Owner = std::shared_ptr<Browser>;
Browser& browser(void* value) { return **static_cast<Owner*>(value); }

bool is_http_uri(const char* uri) {
    gchar* scheme = g_uri_parse_scheme(uri);
    const bool is_http = scheme &&
        (g_ascii_strcasecmp(scheme, "http") == 0 || g_ascii_strcasecmp(scheme, "https") == 0);
    g_free(scheme);
    return is_http;
}

void open_external_uri(Browser* state, const char* uri) {
    GError* error = nullptr;
    if (!g_app_info_launch_default_for_uri(uri, nullptr, &error)) {
        state->emit(3, error ? error->message : "Could not open link in the system browser.");
        if (error) g_error_free(error);
    }
}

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

static void* create_browser(void* parent, const char* application_id, const char* title, int width, int height,
    int developer_tools, int default_context_menu, const char* user_data,
    wb_callback callback, void* context) {
    if (application_id) {
        if (!g_application_id_is_valid(application_id)) {
            fail("Invalid Linux desktop application ID.");
            return nullptr;
        }
        g_set_prgname(application_id);
        gdk_set_program_class(application_id);
    }
    if (parent && !gdk_display_get_default()) gdk_set_allowed_backends("x11");
    if (!gtk_init_check(nullptr, nullptr)) { fail("GTK initialization failed. A graphical display is required."); return nullptr; }
    if (parent && !GDK_IS_X11_DISPLAY(gdk_display_get_default())) {
        fail("GTK embedding requires an X11 display; Wayland embedding is not supported.");
        return nullptr;
    }
    auto state = std::make_shared<Browser>();
    state->callback = callback;
    state->context = context;
    state->default_context_menu = default_context_menu != 0;
    state->embedded = parent != nullptr;
    if (application_id) {
        state->application = gtk_application_new(application_id, G_APPLICATION_NON_UNIQUE);
        GError* error = nullptr;
        if (!g_application_register(G_APPLICATION(state->application), nullptr, &error)) {
            fail(error ? error->message : "Could not register the desktop application.");
            if (error) g_error_free(error);
            return nullptr;
        }
    }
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
    script = webkit_user_script_new(selection_script,
        WEBKIT_USER_CONTENT_INJECT_ALL_FRAMES, WEBKIT_USER_SCRIPT_INJECT_AT_DOCUMENT_START, nullptr, nullptr);
    webkit_user_content_manager_add_script(state->manager, script);
    webkit_user_script_unref(script);
    state->view = WEBKIT_WEB_VIEW(g_object_new(WEBKIT_TYPE_WEB_VIEW,
        "web-context", web_context, "user-content-manager", state->manager, nullptr));
    g_object_unref(web_context);
    g_signal_connect(state->view, "context-menu",
        G_CALLBACK(+[](WebKitWebView*, WebKitContextMenu*, GdkEvent*, WebKitHitTestResult*, gpointer data) -> gboolean {
            return !static_cast<Browser*>(data)->default_context_menu;
        }), state.get());
    g_signal_connect(state->view, "decide-policy",
        G_CALLBACK(+[](WebKitWebView*, WebKitPolicyDecision* decision, WebKitPolicyDecisionType type,
            gpointer data) -> gboolean {
            auto* state = static_cast<Browser*>(data);
            if (!state->open_external_links || type != WEBKIT_POLICY_DECISION_TYPE_NAVIGATION_ACTION)
                return FALSE;
            auto* action = webkit_navigation_policy_decision_get_navigation_action(
                WEBKIT_NAVIGATION_POLICY_DECISION(decision));
            if (webkit_navigation_action_get_navigation_type(action) != WEBKIT_NAVIGATION_TYPE_LINK_CLICKED)
                return FALSE;
            auto* request = webkit_navigation_action_get_request(action);
            const char* uri = webkit_uri_request_get_uri(request);
            if (!uri || !is_http_uri(uri)) return FALSE;
            open_external_uri(state, uri);
            webkit_policy_decision_ignore(decision);
            return TRUE;
        }), state.get());
    g_signal_connect(state->view, "create",
        G_CALLBACK(+[](WebKitWebView*, WebKitNavigationAction* action, gpointer data) -> WebKitWebView* {
            auto* state = static_cast<Browser*>(data);
            if (!state->open_external_links ||
                webkit_navigation_action_get_navigation_type(action) != WEBKIT_NAVIGATION_TYPE_LINK_CLICKED)
                return nullptr;
            auto* request = webkit_navigation_action_get_request(action);
            const char* uri = webkit_uri_request_get_uri(request);
            if (uri && is_http_uri(uri)) open_external_uri(state, uri);
            return nullptr;
        }), state.get());
    webkit_settings_set_enable_developer_extras(webkit_web_view_get_settings(state->view), developer_tools != 0);
    if (developer_tools) {
        g_signal_connect(state->view, "key-press-event",
            G_CALLBACK(+[](GtkWidget* widget, GdkEventKey* event, gpointer) -> gboolean {
                const auto modifiers = event->state & gtk_accelerator_get_default_mod_mask();
                if (modifiers != (GDK_CONTROL_MASK | GDK_SHIFT_MASK) ||
                    gdk_keyval_to_lower(event->keyval) != GDK_KEY_i)
                    return FALSE;
                webkit_web_inspector_show(webkit_web_view_get_inspector(WEBKIT_WEB_VIEW(widget)));
                return TRUE;
            }), nullptr);
    }
    state->window = parent ? gtk_plug_new(static_cast<Window>(reinterpret_cast<uintptr_t>(parent)))
        : state->application ? gtk_application_window_new(state->application)
        : gtk_window_new(GTK_WINDOW_TOPLEVEL);
    gtk_window_set_title(GTK_WINDOW(state->window), title);
    gtk_window_set_default_size(GTK_WINDOW(state->window), width, height);
    gtk_container_add(GTK_CONTAINER(state->window), GTK_WIDGET(state->view));
    g_object_ref(state->view);
    g_signal_connect(state->window, "delete-event",
        G_CALLBACK(+[](GtkWidget*, GdkEvent*, gpointer data) -> gboolean {
            auto* state = static_cast<Browser*>(data);
            if (!state->notify_close) return FALSE;
            state->emit(9);
            return TRUE;
        }), state.get());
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
            if (!g_error_matches(error, WEBKIT_NETWORK_ERROR, WEBKIT_NETWORK_ERROR_CANCELLED))
                state->emit(3, error->message);
            return TRUE;
        }), state.get());
    g_signal_connect(state->view, "web-process-terminated",
        G_CALLBACK(+[](WebKitWebView*, WebKitWebProcessTerminationReason reason, gpointer data) {
            auto* state = static_cast<Browser*>(data);
            state->emit(8, ("WebKit web process terminated (reason " + std::to_string(reason) + ").").c_str());
        }), state.get());
    gtk_widget_show_all(state->window);
    return new Owner(std::move(state));
}

WB_EXPORT void* WB_CALL wb_create(void* parent, const char* title, int width, int height,
    int developer_tools, int default_context_menu, const char* user_data,
    wb_callback callback, void* context) {
    return create_browser(parent, nullptr, title, width, height, developer_tools,
        default_context_menu, user_data, callback, context);
}

WB_EXPORT void* WB_CALL wb_create_linux_desktop(const char* application_id, const char* title,
    int width, int height, int developer_tools, int default_context_menu, const char* user_data,
    wb_callback callback, void* context) {
    return create_browser(nullptr, application_id, title, width, height, developer_tools,
        default_context_menu, user_data, callback, context);
}

WB_EXPORT int WB_CALL wb_window_set_icon(void* value, const char* path) {
    auto& state = browser(value);
    if (!state.open || !state.window) return fail("The browser is closed.");
    if (state.embedded) return fail("Window icons require a standalone window.");
    GError* error = nullptr;
    auto* icon = gdk_pixbuf_new_from_file(path, &error);
    if (!icon) {
        fail(error ? error->message : "Could not load the window icon.");
        if (error) g_error_free(error);
        return 0;
    }
    gtk_window_set_icon(GTK_WINDOW(state.window), icon);
    g_object_unref(icon);
    return 1;
}

WB_EXPORT int WB_CALL wb_show_owned_message_box(void* value, const char* message, const char* title, int icon) {
    auto& state = browser(value);
    if (!state.open || !state.window) return fail("The browser is closed.");
    if (state.embedded) return fail("An owned message box requires a standalone window.");
    if (icon < 0 || icon > 2) return fail("Invalid message box icon.");
    const GtkMessageType type = icon == 0 ? GTK_MESSAGE_INFO : icon == 1 ? GTK_MESSAGE_WARNING : GTK_MESSAGE_ERROR;
    GtkWidget* dialog = gtk_message_dialog_new(GTK_WINDOW(state.window),
        static_cast<GtkDialogFlags>(GTK_DIALOG_MODAL | GTK_DIALOG_DESTROY_WITH_PARENT),
        type, GTK_BUTTONS_OK, "%s", message);
    gtk_window_set_title(GTK_WINDOW(dialog), title);
    g_object_ref_sink(dialog);
    gtk_dialog_run(GTK_DIALOG(dialog));
    gtk_widget_destroy(dialog);
    g_object_unref(dialog);
    return 1;
}

WB_EXPORT void* WB_CALL wb_handle(void* value) {
    auto& state = browser(value);
    if (!state.window) return nullptr;
    auto* window = gtk_widget_get_window(state.window);
    if (!GDK_IS_X11_WINDOW(window)) return nullptr;
    return reinterpret_cast<void*>(static_cast<uintptr_t>(gdk_x11_window_get_xid(window)));
}

WB_EXPORT int WB_CALL wb_is_open(void* value) { return browser(value).open; }
WB_EXPORT int WB_CALL wb_window_action(void* value, int action, int argument) {
    auto& state = browser(value);
    if (!state.open || !state.window) return fail("The browser is closed.");
    if (state.embedded) return fail("Window visibility requires a standalone window.");
    switch (action) {
        case 1:
            gtk_widget_show(state.window);
            gtk_window_deiconify(GTK_WINDOW(state.window));
            break;
        case 2:
            gtk_widget_hide(state.window);
            break;
        case 3:
            gtk_window_present(GTK_WINDOW(state.window));
            break;
        case 10:
            state.notify_close = argument != 0;
            break;
        default:
            return fail("This window action is not supported on Linux.");
    }
    return 1;
}

WB_EXPORT int WB_CALL wb_navigate(void* value, const char* content, int is_html) {
    auto& state = browser(value);
    if (!state.open) return fail("The browser is closed.");
    if (is_html) webkit_web_view_load_html(state.view, content, "about:blank");
    else webkit_web_view_load_uri(state.view, content);
    return 1;
}

WB_EXPORT int WB_CALL wb_set_open_external_links(void* value, int enabled) {
    auto& state = browser(value);
    if (!state.open) return fail("The browser is closed.");
    if (enabled != 0 && enabled != 1) return fail("Invalid external link option.");
    state.open_external_links = enabled != 0;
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
