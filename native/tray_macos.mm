#include "tray_menu.h"
#import <Cocoa/Cocoa.h>
#include <memory>

struct MacTray;
@interface WBTrayDelegate : NSObject
@property(nonatomic, assign) MacTray* owner;
- (void)selectItem:(NSMenuItem*)sender;
@end

struct MacTray {
    NSStatusItem* status = nil;
    WBTrayDelegate* delegate = nil;
    wb_callback callback;
    void* context;
};

@implementation WBTrayDelegate
- (void)selectItem:(NSMenuItem*)sender {
    if (self.owner && sender.enabled)
        self.owner->callback(self.owner->context, static_cast<int>(sender.tag), "");
}
@end

namespace {
NSImage* tray_image(const char* path, bool is_template) {
    NSImage* image;
    if (*path) image = [[NSImage alloc] initWithContentsOfFile:[NSString stringWithUTF8String:path]];
    else {
        image = [[NSImage alloc] initWithSize:NSMakeSize(18, 18)];
        [image lockFocus];
        [[NSColor blackColor] setFill];
        [[NSBezierPath bezierPathWithOvalInRect:NSMakeRect(3, 3, 12, 12)] fill];
        [image unlockFocus];
    }
    if (image) { image.size = NSMakeSize(18, 18); [image setTemplate:is_template]; }
    return image;
}
}

WB_EXPORT void* WB_CALL wb_tray_create(const char* tooltip, const char* icon_path,
    int is_template, wb_callback callback, void* context) {
    @autoreleasepool {
        if (![NSThread isMainThread]) { fail("AppKit tray icons require the process main thread."); return nullptr; }
        bool standalone = NSApp == nil;
        [NSApplication sharedApplication];
        if (standalone) {
            [NSApp setActivationPolicy:NSApplicationActivationPolicyAccessory];
            [NSApp finishLaunching];
        }
        NSImage* image = tray_image(icon_path, is_template != 0);
        if (!image) { fail("The tray image could not be decoded."); return nullptr; }
        auto tray = std::make_unique<MacTray>();
        tray->callback = callback;
        tray->context = context;
        tray->delegate = [WBTrayDelegate new];
        tray->delegate.owner = tray.get();
        tray->status = [[NSStatusBar systemStatusBar] statusItemWithLength:NSSquareStatusItemLength];
        if (!tray->status.button) {
            if (tray->status) [[NSStatusBar systemStatusBar] removeStatusItem:tray->status];
            fail("Could not create an AppKit status item.");
            return nullptr;
        }
        tray->status.button.image = image;
        tray->status.button.toolTip = [NSString stringWithUTF8String:tooltip];
        return tray.release();
    }
}

WB_EXPORT int WB_CALL wb_tray_set_menu(void* value, const wb_tray_menu_item* items, int count) {
    @autoreleasepool {
        if (!validate_tray_menu(items, count)) return 0;
        auto& tray = *static_cast<MacTray*>(value);
        NSMenu* root = [NSMenu new];
        root.autoenablesItems = NO;
        NSMutableDictionary<NSNumber*, NSMenu*>* parents = [NSMutableDictionary dictionaryWithObject:root forKey:@0];
        for (int i = 0; i < count; ++i) {
            const auto& item = items[i];
            NSMenu* parent = parents[@(item.parent_id)];
            if (!parent) return fail("Invalid tray submenu parent.");
            NSMenuItem* entry;
            if (item.flags & 1) entry = [NSMenuItem separatorItem];
            else {
                entry = [[NSMenuItem alloc] initWithTitle:[NSString stringWithUTF8String:item.text]
                    action:@selector(selectItem:) keyEquivalent:@""];
                entry.target = tray.delegate;
                entry.tag = item.id;
                entry.enabled = (item.flags & 2) != 0;
                entry.state = item.flags & 8 ? NSControlStateValueOn : NSControlStateValueOff;
                if (i + 1 < count && items[i + 1].parent_id == item.id) {
                    NSMenu* submenu = [NSMenu new];
                    submenu.autoenablesItems = NO;
                    entry.submenu = submenu;
                    entry.action = nullptr;
                    parents[@(item.id)] = submenu;
                }
            }
            [parent addItem:entry];
        }
        [tray.status.menu cancelTracking];
        tray.status.menu = root;
        return 1;
    }
}

WB_EXPORT int WB_CALL wb_tray_set_tooltip(void* value, const char* tooltip) {
    @autoreleasepool {
        static_cast<MacTray*>(value)->status.button.toolTip = [NSString stringWithUTF8String:tooltip];
        return 1;
    }
}

WB_EXPORT int WB_CALL wb_tray_set_icon(void* value, const char* path, int is_template) {
    @autoreleasepool {
        NSImage* image = tray_image(path, is_template != 0);
        if (!image) return fail("The tray image could not be decoded.");
        static_cast<MacTray*>(value)->status.button.image = image;
        return 1;
    }
}

WB_EXPORT void WB_CALL wb_tray_destroy(void* value) {
    @autoreleasepool {
        auto* tray = static_cast<MacTray*>(value);
        tray->delegate.owner = nullptr;
        [tray->status.menu cancelTracking];
        tray->status.menu = nil;
        [[NSStatusBar systemStatusBar] removeStatusItem:tray->status];
        delete tray;
    }
}
