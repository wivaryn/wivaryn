#pragma once

#if defined(_WIN32)
#define WB_EXPORT extern "C" __declspec(dllexport)
#define WB_CALL __cdecl
#else
#define WB_EXPORT extern "C" __attribute__((visibility("default")))
#define WB_CALL
#endif

using wb_callback = void (WB_CALL *)(void* context, int kind, const char* text);

// ABI 5: all strings UTF-8, all calls and callbacks on the creating UI thread.
// Events: 1 navigation completed, 2 string message, 3 error, 4 closed.
// Application events: 5 authorized request, 6 document invalidated (epoch), 7 policy denied, 8 process failed.
// Window events (Windows feature bit 2): 9 cancellable close request, 10 window state changed.
// Return 1 on success, 0 on failure; wb_last_error is thread-local.
WB_EXPORT int WB_CALL wb_abi_version();
WB_EXPORT const char* WB_CALL wb_last_error();
WB_EXPORT void* WB_CALL wb_create(void* parent, const char* title, int width, int height,
    int developer_tools, int default_context_menu, const char* user_data,
    wb_callback callback, void* context);
WB_EXPORT void* WB_CALL wb_handle(void* browser);
WB_EXPORT int WB_CALL wb_navigate(void* browser, const char* content, int is_html);
WB_EXPORT int WB_CALL wb_set_open_external_links(void* browser, int enabled);
WB_EXPORT int WB_CALL wb_execute(void* browser, const char* script);
WB_EXPORT int WB_CALL wb_poll(void* browser, int wait);
WB_EXPORT int WB_CALL wb_is_open(void* browser);
WB_EXPORT void WB_CALL wb_close(void* browser);
WB_EXPORT void WB_CALL wb_destroy(void* browser);
// Feature bit 1: isolated memory-backed application resources and source-validated commands.
// Feature bit 2: standalone Windows window management (additive ABI 4 extension).
// Feature bit 4: Windows startup centering before HWND creation and first show.
// Feature bit 8: Windows native frame, WebView background and profile color scheme.
// Feature bit 16: Linux standalone window show/hide/activate and close notifications.
// Feature bit 32: Linux application identity and window icons.
// Feature bit 64: message boxes owned by a standalone browser window.
// Feature bit 128: process-wide macOS Dock icon.
// Feature bit 256: macOS standalone window show/hide/activate and close notifications.
WB_EXPORT int WB_CALL wb_features();
// icon: 0 information, 1 warning, 2 error. Blocks until dismissed.
WB_EXPORT int WB_CALL wb_show_owned_message_box(void* browser, const char* message, const char* title, int icon);
#if defined(__APPLE__)
WB_EXPORT int WB_CALL wb_macos_set_dock_icon(const char* path);
#endif
#if defined(_WIN32)
WB_EXPORT void* WB_CALL wb_create_centered(void* parent, const char* title, int width, int height,
    int developer_tools, int default_context_menu, const char* user_data,
    wb_callback callback, void* context);
WB_EXPORT int WB_CALL wb_window_set_chrome(void* browser, int custom);
// State: 0 normal, 1 minimized, 2 maximized; -1 on failure.
WB_EXPORT int WB_CALL wb_window_state(void* browser);
// background_rgb is opaque 0xRRGGBB; dark/follow_system are 0/1. Color scheme is profile-wide.
WB_EXPORT int WB_CALL wb_window_set_theme(void* browser, int dark, unsigned int background_rgb, int follow_system);
#endif
// Actions: 1 show, 2 hide, 3 activate, 10 close notifications (argument=0/1).
// Windows also supports: 4 minimize, 5 maximize, 6 restore, 7 drag,
// 8 resize (argument=HTLEFT..HTBOTTOMRIGHT), 9 system menu, 11 center on cursor screen.
WB_EXPORT int WB_CALL wb_window_action(void* browser, int action, int argument);
#if defined(_WIN32) || defined(__linux__)
WB_EXPORT int WB_CALL wb_window_set_icon(void* browser, const char* path);
#endif
#if defined(__linux__)
WB_EXPORT void* WB_CALL wb_create_linux_desktop(const char* application_id, const char* title,
    int width, int height, int developer_tools, int default_context_menu, const char* user_data,
    wb_callback callback, void* context);
#endif
WB_EXPORT int WB_CALL wb_app_configure(void* browser, const char* origin, const char* script);
WB_EXPORT int WB_CALL wb_app_resource(void* browser, const char* path, const char* content_type,
    const unsigned char* bytes, int length);
// Return 2 for an intentionally dropped stale-document reply.
WB_EXPORT int WB_CALL wb_app_reply(void* browser, unsigned long long epoch, const char* json);

struct wb_tray_menu_item {
    int id;
    int parent_id;
    int flags; // separator=1, enabled=2, checkable=4, checked=8
    const char* text;
};

// Tray callbacks: kind > 0 selected command ID, 0 error text, -1 Windows double click.
// Menu arrays are in preorder; native code copies all labels before returning.
WB_EXPORT void* WB_CALL wb_tray_create(const char* tooltip, const char* icon_path,
    int is_template, wb_callback callback, void* context);
WB_EXPORT int WB_CALL wb_tray_set_menu(void* tray, const wb_tray_menu_item* items, int count);
#if defined(_WIN32)
// Optional Windows extension: rounded owner-drawn menu, dark=0 (light) or 1 (dark).
WB_EXPORT int WB_CALL wb_tray_set_menu_theme(void* tray, int dark);
// Optional Windows extension: enabled=0/1. Enabled single clicks wait for GetDoubleClickTime().
WB_EXPORT int WB_CALL wb_tray_set_double_click(void* tray, int enabled);
#endif
WB_EXPORT int WB_CALL wb_tray_set_tooltip(void* tray, const char* tooltip);
WB_EXPORT int WB_CALL wb_tray_set_icon(void* tray, const char* icon_path, int is_template);
WB_EXPORT void WB_CALL wb_tray_destroy(void* tray);
