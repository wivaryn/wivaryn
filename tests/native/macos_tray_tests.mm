// Run on macOS from the repository root:
// clang++ -std=c++17 -fobjc-arc -I native tests/native/macos_tray_tests.mm -framework Cocoa -o /tmp/wivaryn-tray-tests
// /tmp/wivaryn-tray-tests "$PWD/Logo.png"
#include "platforms/macos/tray_macos.mm"
#include <cassert>
#include <cstdio>

int main(int argc, char** argv) {
    assert(argc == 2);
    @autoreleasepool {
        [NSApplication sharedApplication];
        [NSApp setActivationPolicy:NSApplicationActivationPolicyRegular];
        [NSApp finishLaunching];
        NSImage* icon = [[NSImage alloc] initWithContentsOfFile:[NSString stringWithUTF8String:argv[1]]];
        assert(icon);
        NSApp.applicationIconImage = icon;
        NSSize dock_size = NSApp.applicationIconImage.size;
        NSImage* default_image = tray_image("", true);
        assert(default_image && default_image != NSApp.applicationIconImage);
        assert(!default_image.isTemplate && NSEqualSizes(default_image.size, NSMakeSize(18, 18)));
        assert(NSEqualSizes(NSApp.applicationIconImage.size, dock_size));
        assert(tray_image(argv[1], true).isTemplate);
        assert(!tray_image(argv[1], false).isTemplate);

        // Keep an existing host menu and verify only the tray's own entry is removed.
        NSMenu* main = [NSMenu new];
        NSMenuItem* app = [[NSMenuItem alloc] initWithTitle:@"Host" action:nil keyEquivalent:@""];
        app.submenu = [NSMenu new];
        [main addItem:app];
        NSMenuItem* existing = [[NSMenuItem alloc] initWithTitle:@"Existing" action:nil keyEquivalent:@""];
        existing.submenu = [NSMenu new];
        [main addItem:existing];
        NSApp.mainMenu = main;
        int selected = 0;
        void* value = wb_tray_create("test", "", 1,
            [](void* context, int id, const char*) { *static_cast<int*>(context) = id; }, &selected);
        assert(value);
        auto* tray = static_cast<MacTray*>(value);
        wb_tray_menu_item items[] = {
            {1, 0, 2, "Hello"}, {2, 0, 2, "Options"},
            {3, 2, 2 | 4 | 8, "Checked"}, {4, 2, 0, "Disabled"}, {5, 0, 2, "Quit"}
        };
        assert(wb_tray_set_menu(value, items, 5));
        assert([main itemAtIndex:1] == tray->application_menu_entry);
        NSMenu* fallback = tray->application_menu_entry.submenu;
        assert(fallback != tray->status.menu);
        NSMenu* nested = [fallback itemAtIndex:1].submenu;
        assert(nested != [tray->status.menu itemAtIndex:1].submenu);
        assert([nested itemAtIndex:0].state == NSControlStateValueOn);
        assert(![nested itemAtIndex:1].enabled);
        [tray->delegate selectItem:[nested itemAtIndex:1]];
        assert(selected == 0);
        [tray->delegate selectItem:[nested itemAtIndex:0]];
        assert(selected == 3);
        [tray->delegate selectItem:[fallback itemAtIndex:2]];
        assert(selected == 5);
        assert(wb_tray_set_icon(value, "", 1));
        assert(!tray->status.button.image.isTemplate);
        wb_tray_menu_item replacement[] = {{6, 0, 2, "Updated"}};
        assert(wb_tray_set_menu(value, replacement, 1));
        assert(main.numberOfItems == 3);
        assert([tray->application_menu_entry.submenu itemAtIndex:0].tag == 6);
        assert(wb_tray_set_menu(value, nullptr, 0));
        assert(tray->application_menu_entry.submenu.numberOfItems == 0);
        wb_tray_destroy(value);
        assert(NSApp.mainMenu == main && main.numberOfItems == 2);
        assert([main itemAtIndex:1] == existing);

        // Accessory applications retain status-bar-only behavior.
        [NSApp setActivationPolicy:NSApplicationActivationPolicyAccessory];
        value = wb_tray_create("accessory", "", 1, [](void*, int, const char*) {}, nullptr);
        assert(value && wb_tray_set_menu(value, items, 5));
        assert(!static_cast<MacTray*>(value)->application_menu_entry);
        wb_tray_destroy(value);
        assert(main.numberOfItems == 2);
        puts("PASS: full-color application icon, Dock size preserved, custom template icons, menu mirroring, callbacks, updates, cleanup, accessory mode.");
    }
}
