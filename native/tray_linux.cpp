#include "tray_menu.h"
#include <gtk/gtk.h>
#include <libayatana-appindicator/app-indicator.h>
#include <memory>
#include <unordered_map>

namespace {
struct Tray {
    AppIndicator* indicator = nullptr;
    GtkWidget* menu = nullptr;
    wb_callback callback;
    void* context;
};

struct Command {
    Tray* tray;
    int id;
    bool checked;
};

bool validate_image(const char* path) {
    if (!*path) return true;
    GError* error = nullptr;
    auto* image = gdk_pixbuf_new_from_file(path, &error);
    if (!image) {
        fail(error ? error->message : "Could not decode the tray image.");
        if (error) g_error_free(error);
        return false;
    }
    g_object_unref(image);
    return true;
}

bool has_tray_host() {
    GError* error = nullptr;
    auto* connection = g_bus_get_sync(G_BUS_TYPE_SESSION, nullptr, &error);
    if (!connection) {
        fail(error ? error->message : "No D-Bus session bus is available.");
        if (error) g_error_free(error);
        return false;
    }
    auto* result = g_dbus_connection_call_sync(connection, "org.freedesktop.DBus",
        "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameHasOwner",
        g_variant_new("(s)", "org.kde.StatusNotifierWatcher"), G_VARIANT_TYPE("(b)"),
        G_DBUS_CALL_FLAGS_NONE, 3000, nullptr, &error);
    g_object_unref(connection);
    if (!result) {
        fail(error ? error->message : "Could not query the StatusNotifier host.");
        if (error) g_error_free(error);
        return false;
    }
    gboolean present = FALSE;
    g_variant_get(result, "(b)", &present);
    g_variant_unref(result);
    if (!present) {
        fail("No StatusNotifierWatcher is available. Enable an AppIndicator/StatusNotifier desktop tray host.");
        return false;
    }
    return true;
}

void activate(GtkMenuItem* item, gpointer data) {
    auto& command = *static_cast<Command*>(data);
    if (!gtk_widget_is_sensitive(GTK_WIDGET(item))) return;
    if (GTK_IS_CHECK_MENU_ITEM(item))
        gtk_check_menu_item_set_active(GTK_CHECK_MENU_ITEM(item), command.checked);
    command.tray->callback(command.tray->context, command.id, "");
}
}

WB_EXPORT void* WB_CALL wb_tray_create(const char* tooltip, const char* icon_path,
    int, wb_callback callback, void* context) {
    if (!gdk_display_get_default()) gdk_set_allowed_backends("x11,*");
    if (!gtk_init_check(nullptr, nullptr)) { fail("GTK tray initialization requires a graphical display."); return nullptr; }
    if (!has_tray_host()) return nullptr;
    if (!validate_image(icon_path)) return nullptr;
    static unsigned long next_id = 0;
    const auto id = "wpfdevelopers-tray-" + std::to_string(++next_id);
    auto tray = std::make_unique<Tray>();
    tray->callback = callback;
    tray->context = context;
    tray->indicator = app_indicator_new(id.c_str(), *icon_path ? icon_path : "applications-internet",
        APP_INDICATOR_CATEGORY_APPLICATION_STATUS);
    if (!tray->indicator) { fail("Could not create an Ayatana AppIndicator."); return nullptr; }
    tray->menu = gtk_menu_new();
    g_object_ref_sink(tray->menu);
    app_indicator_set_menu(tray->indicator, GTK_MENU(tray->menu));
    app_indicator_set_title(tray->indicator, tooltip);
    app_indicator_set_icon_full(tray->indicator, *icon_path ? icon_path : "applications-internet", tooltip);
    app_indicator_set_status(tray->indicator, APP_INDICATOR_STATUS_ACTIVE);
    return tray.release();
}

WB_EXPORT int WB_CALL wb_tray_set_menu(void* value, const wb_tray_menu_item* items, int count) {
    if (!validate_tray_menu(items, count)) return 0;
    auto& tray = *static_cast<Tray*>(value);
    GtkWidget* root = gtk_menu_new();
    g_object_ref_sink(root);
    std::unordered_map<int, GtkWidget*> parents{{0, root}};
    for (int i = 0; i < count; ++i) {
        const auto& item = items[i];
        auto parent = parents.find(item.parent_id);
        if (parent == parents.end()) {
            gtk_widget_destroy(root);
            g_object_unref(root);
            return fail("Invalid tray submenu parent.");
        }
        GtkWidget* entry;
        if (item.flags & 1) entry = gtk_separator_menu_item_new();
        else if (item.flags & 4) {
            entry = gtk_check_menu_item_new_with_label(item.text);
            gtk_check_menu_item_set_active(GTK_CHECK_MENU_ITEM(entry), (item.flags & 8) != 0);
        } else entry = gtk_menu_item_new_with_label(item.text);
        gtk_widget_set_sensitive(entry, (item.flags & 2) != 0);
        gtk_menu_shell_append(GTK_MENU_SHELL(parent->second), entry);
        if (i + 1 < count && items[i + 1].parent_id == item.id) {
            GtkWidget* submenu = gtk_menu_new();
            gtk_menu_item_set_submenu(GTK_MENU_ITEM(entry), submenu);
            parents.emplace(item.id, submenu);
        } else if (!(item.flags & 1) && (item.flags & 2)) {
            auto* command = new Command{&tray, item.id, (item.flags & 8) != 0};
            g_signal_connect_data(entry, "activate", G_CALLBACK(activate), command,
                +[](gpointer data, GClosure*) { delete static_cast<Command*>(data); }, GConnectFlags(0));
        }
    }
    gtk_widget_show_all(root);
    app_indicator_set_menu(tray.indicator, GTK_MENU(root));
    gtk_widget_destroy(tray.menu);
    g_object_unref(tray.menu);
    tray.menu = root;
    return 1;
}

WB_EXPORT int WB_CALL wb_tray_set_tooltip(void* value, const char* tooltip) {
    auto& tray = *static_cast<Tray*>(value);
    app_indicator_set_title(tray.indicator, tooltip);
    const std::string path = app_indicator_get_icon(tray.indicator);
    app_indicator_set_icon_full(tray.indicator, path.c_str(), tooltip);
    return 1;
}

WB_EXPORT int WB_CALL wb_tray_set_icon(void* value, const char* path, int) {
    if (!validate_image(path)) return 0;
    auto& tray = *static_cast<Tray*>(value);
    app_indicator_set_icon_full(tray.indicator, *path ? path : "applications-internet",
        app_indicator_get_title(tray.indicator));
    return 1;
}

WB_EXPORT void WB_CALL wb_tray_destroy(void* value) {
    auto* tray = static_cast<Tray*>(value);
    app_indicator_set_status(tray->indicator, APP_INDICATOR_STATUS_PASSIVE);
    g_object_unref(tray->indicator);
    gtk_widget_destroy(tray->menu);
    g_object_unref(tray->menu);
    delete tray;
}
