#pragma once

#if defined(_WIN32)
#define WB_EXPORT extern "C" __declspec(dllexport)
#define WB_CALL __cdecl
#else
#define WB_EXPORT extern "C" __attribute__((visibility("default")))
#define WB_CALL
#endif

using wb_callback = void (WB_CALL *)(void* context, int kind, const char* text);

// ABI 2: all strings UTF-8, all calls and callbacks on the creating UI thread.
// Events: 1 navigation completed, 2 string message, 3 error, 4 closed.
// Return 1 on success, 0 on failure; wb_last_error is thread-local.
WB_EXPORT int WB_CALL wb_abi_version();
WB_EXPORT const char* WB_CALL wb_last_error();
WB_EXPORT void* WB_CALL wb_create(void* parent, const char* title, int width, int height,
    int developer_tools, const char* user_data, wb_callback callback, void* context);
WB_EXPORT void* WB_CALL wb_handle(void* browser);
WB_EXPORT int WB_CALL wb_navigate(void* browser, const char* content, int is_html);
WB_EXPORT int WB_CALL wb_execute(void* browser, const char* script);
WB_EXPORT int WB_CALL wb_poll(void* browser, int wait);
WB_EXPORT int WB_CALL wb_is_open(void* browser);
WB_EXPORT void WB_CALL wb_close(void* browser);
WB_EXPORT void WB_CALL wb_destroy(void* browser);

struct wb_tray_menu_item {
    int id;
    int parent_id;
    int flags; // separator=1, enabled=2, checkable=4, checked=8
    const char* text;
};

// Tray callbacks use kind > 0 for a selected command ID, or 0 with error text.
// Menu arrays are in preorder; native code copies all labels before returning.
WB_EXPORT void* WB_CALL wb_tray_create(const char* tooltip, const char* icon_path,
    int is_template, wb_callback callback, void* context);
WB_EXPORT int WB_CALL wb_tray_set_menu(void* tray, const wb_tray_menu_item* items, int count);
WB_EXPORT int WB_CALL wb_tray_set_tooltip(void* tray, const char* tooltip);
WB_EXPORT int WB_CALL wb_tray_set_icon(void* tray, const char* icon_path, int is_template);
WB_EXPORT void WB_CALL wb_tray_destroy(void* tray);
