#include "tray_menu.h"
#include "windows_strings.h"
#include <shellapi.h>
#include <memory>
#include <unordered_map>

namespace {
constexpr UINT tray_message = WM_APP + 71;

struct Menu {
    HMENU handle = CreatePopupMenu();
    ~Menu() { if (handle) DestroyMenu(handle); }
};

struct Tray : std::enable_shared_from_this<Tray> {
    HWND window = nullptr;
    NOTIFYICONDATAW data{};
    std::shared_ptr<Menu> menu;
    HICON icon = nullptr;
    wb_callback callback = nullptr;
    void* context = nullptr;
    std::unordered_set<int> commands;
    bool alive = true;
    bool tracking = false;

    void emit(int id, const char* text = "") const { if (alive) callback(context, id, text); }
};

using TrayOwner = std::shared_ptr<Tray>;
Tray& tray_state(void* value) { return **static_cast<TrayOwner*>(value); }

int shell_error(const char* operation) {
    return fail(std::string(operation) + " failed (Win32 " + std::to_string(GetLastError()) + ").");
}

bool add_icon(Tray& tray) {
    if (!Shell_NotifyIconW(NIM_ADD, &tray.data)) {
        shell_error("Add notification icon; a desktop notification area is required");
        return false;
    }
    tray.data.uVersion = NOTIFYICON_VERSION_4;
    if (!Shell_NotifyIconW(NIM_SETVERSION, &tray.data)) {
        Shell_NotifyIconW(NIM_DELETE, &tray.data);
        shell_error("Set notification icon version");
        return false;
    }
    return true;
}

void popup(Tray& tray) {
    if (!tray.menu || tray.tracking || !tray.alive) return;
    // A host timer can replace the menu or dispose the icon inside the modal menu loop.
    auto owner = tray.shared_from_this();
    auto menu = tray.menu;
    POINT position{};
    if (!GetCursorPos(&position)) { shell_error("Get tray menu position"); tray.emit(0, wb_error.c_str()); return; }
    SetForegroundWindow(tray.window);
    tray.tracking = true;
    const UINT command = TrackPopupMenuEx(menu->handle, TPM_RETURNCMD | TPM_RIGHTBUTTON,
        position.x, position.y, tray.window, nullptr);
    tray.tracking = false;
    if (tray.alive && tray.menu == menu && command && tray.commands.count(static_cast<int>(command)))
        tray.emit(static_cast<int>(command));
    if (tray.window) PostMessageW(tray.window, WM_NULL, 0, 0);
}

LRESULT CALLBACK tray_proc(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    static const UINT taskbar_created = RegisterWindowMessageW(L"TaskbarCreated");
    auto* tray = reinterpret_cast<Tray*>(GetWindowLongPtrW(window, GWLP_USERDATA));
    if (message == WM_NCCREATE) {
        tray = static_cast<Tray*>(reinterpret_cast<CREATESTRUCTW*>(lparam)->lpCreateParams);
        SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(tray));
    }
    if (tray) {
        if (message == taskbar_created && taskbar_created != 0) {
            if (!add_icon(*tray)) tray->emit(0, wb_error.c_str());
            return 0;
        }
        if (message == tray_message) {
            const auto notification = LOWORD(lparam);
            if (notification == WM_CONTEXTMENU || notification == NIN_SELECT || notification == NIN_KEYSELECT)
                popup(*tray);
            return 0;
        }
        if (message == WM_COMMAND) {
            const int id = static_cast<int>(wparam);
            if (tray->commands.count(id)) tray->emit(id);
            return 0;
        }
        if (message == WM_NCDESTROY)
            SetWindowLongPtrW(window, GWLP_USERDATA, 0);
    }
    return DefWindowProcW(window, message, wparam, lparam);
}

HICON load_icon(const char* path) {
    if (*path) return static_cast<HICON>(LoadImageW(nullptr, wide(path).c_str(), IMAGE_ICON,
        GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), LR_LOADFROMFILE));
    return CopyIcon(LoadIconW(nullptr, IDI_APPLICATION));
}
}

WB_EXPORT void* WB_CALL wb_tray_create(const char* tooltip, const char* icon_path,
    int, wb_callback callback, void* context) {
    static const ATOM window_class = [] {
        WNDCLASSW type{};
        type.hInstance = GetModuleHandleW(nullptr);
        type.lpfnWndProc = tray_proc;
        type.lpszClassName = L"WPFDevelopersTrayHost";
        return RegisterClassW(&type);
    }();
    if (!window_class) { shell_error("Register tray window class"); return nullptr; }
    auto tray = std::make_shared<Tray>();
    tray->callback = callback;
    tray->context = context;
    tray->icon = load_icon(icon_path);
    if (!tray->icon) { shell_error("Load tray icon (.ico required)"); return nullptr; }
    tray->window = CreateWindowExW(WS_EX_TOOLWINDOW, MAKEINTATOM(window_class), L"", WS_POPUP,
        0, 0, 0, 0, nullptr, nullptr, GetModuleHandleW(nullptr), tray.get());
    if (!tray->window) {
        shell_error("Create tray event window");
        DestroyIcon(tray->icon);
        return nullptr;
    }
    auto& data = tray->data;
    data.cbSize = sizeof(data);
    data.hWnd = tray->window;
    data.uID = 1;
    data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP;
    data.uCallbackMessage = tray_message;
    data.hIcon = tray->icon;
    wcsncpy_s(data.szTip, wide(tooltip).c_str(), _TRUNCATE);
    if (!add_icon(*tray)) {
        DestroyWindow(tray->window);
        DestroyIcon(tray->icon);
        return nullptr;
    }
    return new TrayOwner(std::move(tray));
}

WB_EXPORT int WB_CALL wb_tray_set_menu(void* value, const wb_tray_menu_item* items, int count) {
    if (!validate_tray_menu(items, count)) return 0;
    auto& tray = tray_state(value);
    auto next = std::make_shared<Menu>();
    HMENU root = next->handle;
    if (!root) return shell_error("Create tray menu");
    std::unordered_map<int, HMENU> parents{{0, root}};
    std::unordered_set<int> commands;
    for (int i = 0; i < count; ++i) {
        const auto& item = items[i];
        const auto parent = parents.find(item.parent_id);
        if (parent == parents.end()) return fail("Invalid tray submenu parent.");
        bool has_children = i + 1 < count && items[i + 1].parent_id == item.id;
        HMENU submenu = has_children ? CreatePopupMenu() : nullptr;
        if (has_children && !submenu) return shell_error("Create tray submenu");
        MENUITEMINFOW info{sizeof(info)};
        info.fMask = MIIM_FTYPE | MIIM_STATE | MIIM_ID;
        info.fType = item.flags & 1 ? MFT_SEPARATOR : MFT_STRING;
        info.fState = (item.flags & 2 ? MFS_ENABLED : MFS_DISABLED) |
            (item.flags & 8 ? MFS_CHECKED : MFS_UNCHECKED);
        info.wID = item.id;
        auto label = wide(item.text);
        if (!(item.flags & 1)) { info.fMask |= MIIM_STRING; info.dwTypeData = label.data(); }
        if (submenu) { info.fMask |= MIIM_SUBMENU; info.hSubMenu = submenu; }
        if (!InsertMenuItemW(parent->second, GetMenuItemCount(parent->second), TRUE, &info)) {
            if (submenu) DestroyMenu(submenu);
            return shell_error("Insert tray menu item");
        }
        if (submenu) parents.emplace(item.id, submenu);
        else if (!(item.flags & 1) && (item.flags & 2)) commands.insert(item.id);
    }
    if (tray.tracking) EndMenu();
    tray.menu = std::move(next);
    tray.commands = std::move(commands);
    return 1;
}

WB_EXPORT int WB_CALL wb_tray_set_tooltip(void* value, const char* tooltip) {
    auto& tray = tray_state(value);
    auto next = tray.data;
    next.uFlags = NIF_TIP | NIF_SHOWTIP;
    wcsncpy_s(next.szTip, wide(tooltip).c_str(), _TRUNCATE);
    if (!Shell_NotifyIconW(NIM_MODIFY, &next)) return shell_error("Update tray tooltip");
    wcsncpy_s(tray.data.szTip, next.szTip, _TRUNCATE);
    return 1;
}

WB_EXPORT int WB_CALL wb_tray_set_icon(void* value, const char* icon_path, int) {
    auto& tray = tray_state(value);
    HICON icon = load_icon(icon_path);
    if (!icon) return shell_error("Load tray icon (.ico required)");
    auto next = tray.data;
    next.uFlags = NIF_ICON;
    next.hIcon = icon;
    if (!Shell_NotifyIconW(NIM_MODIFY, &next)) {
        DestroyIcon(icon);
        return shell_error("Update tray icon");
    }
    DestroyIcon(tray.icon);
    tray.icon = icon;
    tray.data.hIcon = icon;
    return 1;
}

WB_EXPORT void WB_CALL wb_tray_destroy(void* value) {
    auto& tray = tray_state(value);
    tray.alive = false;
    if (tray.tracking) EndMenu();
    Shell_NotifyIconW(NIM_DELETE, &tray.data);
    DestroyWindow(tray.window);
    tray.window = nullptr;
    tray.menu.reset();
    DestroyIcon(tray.icon);
    delete static_cast<TrayOwner*>(value);
}
