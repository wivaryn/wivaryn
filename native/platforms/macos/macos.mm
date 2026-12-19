#include "common.h"
#include "selection_script.h"
#import <Cocoa/Cocoa.h>
#import <WebKit/WebKit.h>
#include <cstdlib>
#include <dlfcn.h>
#include <memory>

struct Browser;
using DeveloperToolsShortcut = const char* (*)(void*);
@interface WBWebView : WKWebView
@property(nonatomic, assign) BOOL defaultContextMenuEnabled;
@end

@interface WBDelegate : NSObject <WKScriptMessageHandler, WKNavigationDelegate, NSWindowDelegate>
@property(nonatomic, assign) Browser* owner;
@end

struct Browser {
    NSWindow* window = nil;
    WKWebView* view = nil;
    WBDelegate* delegate = nil;
    wb_callback callback;
    void* context;
    bool alive = true;
    bool open = true;
    bool open_external_links = false;
    bool notify_close = false;
    void* developer_tools_library = nullptr;
    DeveloperToolsShortcut developer_tools_shortcut = nullptr;
    id developer_tools_monitor = nil;
    void emit(int kind, const char* text = "") const {
        if (alive) callback(context, kind, text);
    }
    ~Browser() {
        if (developer_tools_monitor) [NSEvent removeMonitor:developer_tools_monitor];
        if (developer_tools_library) dlclose(developer_tools_library);
    }
};

@implementation WBWebView
- (NSMenu*)menuForEvent:(NSEvent*)event {
    return self.defaultContextMenuEnabled ? [super menuForEvent:event] : nil;
}
@end

@implementation WBDelegate
- (void)userContentController:(WKUserContentController*)controller didReceiveScriptMessage:(WKScriptMessage*)message {
    if (!self.owner) return;
    if ([message.body isKindOfClass:[NSString class]])
        self.owner->emit(2, [(NSString*)message.body UTF8String]);
    else self.owner->emit(3, "JavaScript messages must be strings.");
}
- (void)webView:(WKWebView*)webView didFinishNavigation:(WKNavigation*)navigation {
    if (self.owner) self.owner->emit(1, webView.URL.absoluteString.UTF8String ?: "about:blank");
}
- (void)webView:(WKWebView*)webView didFailNavigation:(WKNavigation*)navigation withError:(NSError*)error {
    if (self.owner) self.owner->emit(3, error.localizedDescription.UTF8String);
}
- (void)webView:(WKWebView*)webView didFailProvisionalNavigation:(WKNavigation*)navigation withError:(NSError*)error {
    if (self.owner) self.owner->emit(3, error.localizedDescription.UTF8String);
}
- (void)webView:(WKWebView*)webView decidePolicyForNavigationAction:(WKNavigationAction*)navigationAction
    decisionHandler:(void (^)(WKNavigationActionPolicy))decisionHandler {
    Browser* owner = self.owner;
    NSURL* url = navigationAction.request.URL;
    NSString* scheme = url.scheme;
    BOOL externalLink = owner && owner->open_external_links &&
        navigationAction.navigationType == WKNavigationTypeLinkActivated &&
        ([scheme caseInsensitiveCompare:@"http"] == NSOrderedSame ||
         [scheme caseInsensitiveCompare:@"https"] == NSOrderedSame);
    if (externalLink) {
        if (![[NSWorkspace sharedWorkspace] openURL:url])
            owner->emit(3, "Could not open link in the system browser.");
        decisionHandler(WKNavigationActionPolicyCancel);
        return;
    }
    decisionHandler(WKNavigationActionPolicyAllow);
}
- (void)webViewWebContentProcessDidTerminate:(WKWebView*)webView {
    if (self.owner) self.owner->emit(8, "The WKWebView content process terminated.");
}
- (BOOL)windowShouldClose:(NSWindow*)sender {
    if (self.owner && self.owner->notify_close) {
        self.owner->emit(9);
        return NO;
    }
    return YES;
}
- (void)windowWillClose:(NSNotification*)notification {
    if (self.owner) {
        self.owner->open = false;
        self.owner->emit(4);
    }
}
@end

namespace {
using Owner = std::shared_ptr<Browser>;
Browser& browser(void* value) { return **static_cast<Owner*>(value); }
}

WB_EXPORT int WB_CALL wb_macos_set_dock_icon(const char* path) {
    @autoreleasepool {
        if (![NSThread isMainThread]) return fail("The macOS Dock icon must be set on the main thread.");
        NSImage* image = [[NSImage alloc] initWithContentsOfFile:[NSString stringWithUTF8String:path]];
        if (!image) return fail("The macOS Dock icon image could not be decoded.");
        [NSApplication sharedApplication];
        [NSApp setApplicationIconImage:image];
        return 1;
    }
}

WB_EXPORT void* WB_CALL wb_create(void* parent, const char* title, int width, int height,
    int developer_tools, int default_context_menu, const char*, wb_callback callback, void* context) {
    @autoreleasepool {
        if (![NSThread isMainThread]) { fail("AppKit WebViews must be created on the process main thread."); return nullptr; }
        if (developer_tools) {
            if (@available(macOS 13.3, *)) { }
            else { fail("Developer tools require macOS 13.3 or later."); return nullptr; }
        }
        [NSApplication sharedApplication];
        auto state = std::make_shared<Browser>();
        state->callback = callback;
        state->context = context;
        state->delegate = [WBDelegate new];
        state->delegate.owner = state.get();
        WKWebViewConfiguration* configuration = [WKWebViewConfiguration new];
        [configuration.userContentController addScriptMessageHandler:state->delegate name:@"external"];
        NSString* bridge = @"window.external = window.external || {};"
            @"window.external.sendMessage = message => window.webkit.messageHandlers.external.postMessage(JSON.stringify(String(message)));";
        [configuration.userContentController addUserScript:[[WKUserScript alloc]
            initWithSource:bridge injectionTime:WKUserScriptInjectionTimeAtDocumentStart forMainFrameOnly:YES]];
        [configuration.userContentController addUserScript:[[WKUserScript alloc]
            initWithSource:[NSString stringWithUTF8String:selection_script]
            injectionTime:WKUserScriptInjectionTimeAtDocumentStart forMainFrameOnly:NO]];
        state->view = [[WBWebView alloc] initWithFrame:NSMakeRect(0, 0, width, height) configuration:configuration];
        ((WBWebView*)state->view).defaultContextMenuEnabled = default_context_menu != 0;
        const char* devtools_path = std::getenv("WIVARYN_MACOS_DEVTOOLS_LIBRARY");
        if (developer_tools && devtools_path && *devtools_path) {
            state->developer_tools_library = dlopen(devtools_path, RTLD_NOW | RTLD_LOCAL);
            if (!state->developer_tools_library) {
                const char* error = dlerror();
                fail(error ? error : "Could not load the macOS development inspector.");
                return nullptr;
            }
            auto shortcut = reinterpret_cast<DeveloperToolsShortcut>(
                dlsym(state->developer_tools_library, "wb_macos_toggle_developer_tools"));
            if (!shortcut) {
                const char* error = dlerror();
                fail(error ? error : "The macOS development inspector entry point is missing.");
                return nullptr;
            }
            auto enable = reinterpret_cast<DeveloperToolsShortcut>(
                dlsym(state->developer_tools_library, "wb_macos_enable_developer_tools"));
            if (!enable) {
                fail("The macOS development inspector helper is outdated. Update Wivaryn.Cli and rebuild the application.");
                return nullptr;
            }
            if (const char* error = enable((__bridge void*)state->view)) {
                fail(error);
                return nullptr;
            }
            state->developer_tools_shortcut = shortcut;
        }
        state->view.navigationDelegate = state->delegate;
        state->view.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable;
        if (@available(macOS 13.3, *)) state->view.inspectable = developer_tools != 0;
        if (parent) {
            NSView* host = (__bridge NSView*)parent;
            state->view.frame = host.bounds;
            [host addSubview:state->view];
        } else {
            [NSApp setActivationPolicy:NSApplicationActivationPolicyRegular];
            state->window = [[NSWindow alloc] initWithContentRect:NSMakeRect(0, 0, width, height)
                styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable |
                    NSWindowStyleMaskResizable | NSWindowStyleMaskMiniaturizable
                backing:NSBackingStoreBuffered defer:NO];
            state->window.releasedWhenClosed = NO;
            state->window.title = [NSString stringWithUTF8String:title];
            state->window.delegate = state->delegate;
            state->window.contentView = state->view;
            [state->window center];
            [state->window makeKeyAndOrderFront:nil];
            [NSApp finishLaunching];
            [NSApp activateIgnoringOtherApps:YES];
        }
        if (state->developer_tools_shortcut) {
            std::weak_ptr<Browser> weak_state = state;
            state->developer_tools_monitor = [NSEvent addLocalMonitorForEventsMatchingMask:NSEventMaskKeyDown
                handler:^NSEvent*(NSEvent* event) {
                    auto owner = weak_state.lock();
                    if (!owner || !owner->alive || !owner->open || !owner->view.window ||
                        event.window != owner->view.window || !event.window.isKeyWindow)
                        return event;
                    NSResponder* responder = event.window.firstResponder;
                    if (![responder isKindOfClass:[NSView class]] ||
                        ![(NSView*)responder isDescendantOf:owner->view])
                        return event;
                    NSEventModifierFlags modifiers = event.modifierFlags &
                        (NSEventModifierFlagCommand | NSEventModifierFlagOption |
                         NSEventModifierFlagControl | NSEventModifierFlagShift);
                    if (modifiers != (NSEventModifierFlagCommand | NSEventModifierFlagOption) ||
                        ![event.charactersIgnoringModifiers.lowercaseString isEqualToString:@"i"])
                        return event;
                    if (!event.isARepeat) {
                        const char* error = owner->developer_tools_shortcut((__bridge void*)owner->view);
                        if (error) owner->emit(3, error);
                    }
                    return nil;
                }];
            if (!state->developer_tools_monitor) {
                fail("Could not register the macOS development inspector shortcut.");
                return nullptr;
            }
        }
        return new Owner(std::move(state));
    }
}

WB_EXPORT void* WB_CALL wb_handle(void* value) { return (__bridge void*)browser(value).view; }
WB_EXPORT int WB_CALL wb_is_open(void* value) { return browser(value).open; }

WB_EXPORT int WB_CALL wb_window_action(void* value, int action, int argument) {
    @autoreleasepool {
        auto& state = browser(value);
        if (!state.open) return fail("The browser is closed.");
        if (!state.window) return fail("Window visibility requires a standalone window.");
        switch (action) {
            case 1:
                if (state.window.miniaturized) [state.window deminiaturize:nil];
                [state.window orderFront:nil];
                return 1;
            case 2:
                [state.window orderOut:nil];
                return 1;
            case 3:
                [state.window makeKeyAndOrderFront:nil];
                [NSApp activateIgnoringOtherApps:YES];
                return 1;
            case 10:
                if (argument != 0 && argument != 1) return fail("Invalid close notification flag.");
                state.notify_close = argument != 0;
                return 1;
            default:
                return fail("This window action is not supported on macOS.");
        }
    }
}

WB_EXPORT int WB_CALL wb_show_owned_message_box(void* value, const char* message, const char* title, int icon) {
    @autoreleasepool {
        auto& state = browser(value);
        if (!state.open) return fail("The browser is closed.");
        if (!state.window) return fail("An owned message box requires a standalone window.");
        if (icon < 0 || icon > 2) return fail("Invalid message box icon.");
        NSAlert* alert = [NSAlert new];
        alert.messageText = [NSString stringWithUTF8String:title];
        alert.informativeText = [NSString stringWithUTF8String:message];
        alert.alertStyle = icon == 0 ? NSAlertStyleInformational
            : icon == 1 ? NSAlertStyleWarning : NSAlertStyleCritical;
        [alert addButtonWithTitle:@"OK"];
        __block BOOL finished = NO;
        [alert beginSheetModalForWindow:state.window completionHandler:^(NSModalResponse) {
            finished = YES;
        }];
        while (!finished && state.open) {
            NSEvent* event = [NSApp nextEventMatchingMask:NSEventMaskAny
                untilDate:[NSDate dateWithTimeIntervalSinceNow:0.016]
                inMode:NSDefaultRunLoopMode dequeue:YES];
            if (event) [NSApp sendEvent:event];
            [NSApp updateWindows];
        }
        if (!finished) {
            [state.window endSheet:alert.window];
            return fail("The owner window closed while the message box was open.");
        }
        return 1;
    }
}

WB_EXPORT int WB_CALL wb_navigate(void* value, const char* content, int is_html) {
    @autoreleasepool {
        auto& state = browser(value);
        if (!state.open) return fail("The browser is closed.");
        NSString* text = [NSString stringWithUTF8String:content];
        if (is_html) [state.view loadHTMLString:text baseURL:nil];
        else {
            NSURL* url = [NSURL URLWithString:text];
            if (!url) return fail("The navigation URL is invalid.");
            if (url.fileURL)
                [state.view loadFileURL:url allowingReadAccessToURL:[url URLByDeletingLastPathComponent]];
            else [state.view loadRequest:[NSURLRequest requestWithURL:url]];
        }
        return 1;
    }
}

WB_EXPORT int WB_CALL wb_set_open_external_links(void* value, int enabled) {
    auto& state = browser(value);
    if (!state.open) return fail("The browser is closed.");
    if (enabled != 0 && enabled != 1) return fail("Invalid external link option.");
    state.open_external_links = enabled != 0;
    return 1;
}

WB_EXPORT int WB_CALL wb_execute(void* value, const char* script) {
    @autoreleasepool {
        auto owner = *static_cast<Owner*>(value);
        if (!owner->open) return fail("The browser is closed.");
        [owner->view evaluateJavaScript:[NSString stringWithUTF8String:script]
            completionHandler:^(id, NSError* error) {
                if (error) owner->emit(3, error.localizedDescription.UTF8String);
            }];
        return 1;
    }
}

WB_EXPORT int WB_CALL wb_poll(void*, int wait) {
    @autoreleasepool {
        NSDate* until = wait ? [NSDate dateWithTimeIntervalSinceNow:0.016] : [NSDate distantPast];
        NSEvent* event = [NSApp nextEventMatchingMask:NSEventMaskAny untilDate:until
            inMode:NSDefaultRunLoopMode dequeue:YES];
        if (event) [NSApp sendEvent:event];
        [NSApp updateWindows];
        return 1;
    }
}

WB_EXPORT void WB_CALL wb_close(void* value) {
    auto& state = browser(value);
    if (!state.open) return;
    if (state.window) [state.window close];
    else {
        [state.view removeFromSuperview];
        state.open = false;
        state.emit(4);
    }
}

WB_EXPORT void WB_CALL wb_destroy(void* value) {
    auto& state = browser(value);
    state.alive = false;
    state.delegate.owner = nullptr;
    state.view.navigationDelegate = nil;
    [state.view.configuration.userContentController removeScriptMessageHandlerForName:@"external"];
    [state.view stopLoading];
    wb_close(value);
    delete static_cast<Owner*>(value);
}
