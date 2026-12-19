// On macOS: clang++ -std=c++17 -fobjc-arc -I native tests/native/macos_window_tests.mm -framework Cocoa -framework WebKit -o /tmp/wivaryn-window-tests
// Run /tmp/wivaryn-window-tests in a graphical session.
#include "common.cpp"
#include "platforms/macos/macos.mm"
#include <cassert>

struct Events {
    int closing = 0;
    int closed = 0;
};

int main() {
    @autoreleasepool {
        Events events;
        auto callback = [](void* context, int kind, const char*) {
            auto& events = *static_cast<Events*>(context);
            if (kind == 9) ++events.closing;
            if (kind == 4) ++events.closed;
        };
        assert((wb_features() & 256) != 0);
        void* value = wb_create(nullptr, "Window test", 320, 240, 0, 1, "", callback, &events);
        assert(value);
        NSWindow* window = browser(value).window;
        assert(window && window.visible);
        assert(wb_window_action(value, 2, 0) && !window.visible);
        assert(wb_is_open(value));
        assert(wb_window_action(value, 1, 0) && window.visible);
        [window miniaturize:nil];
        assert(window.miniaturized);
        assert(wb_window_action(value, 1, 0) && !window.miniaturized);
        assert(wb_window_action(value, 3, 0));
        assert(!wb_window_action(value, 10, 2));
        assert(wb_window_action(value, 10, 1));
        [window performClose:nil];
        assert(events.closing == 1 && wb_is_open(value));
        wb_close(value);
        assert(events.closed == 1 && !wb_is_open(value));
        assert(!wb_window_action(value, 1, 0));
        wb_destroy(value);

        value = wb_create(nullptr, "Close test", 320, 240, 0, 1, "", callback, &events);
        assert(value && wb_window_action(value, 10, 1));
        assert(wb_window_action(value, 10, 0));
        [browser(value).window performClose:nil];
        assert(events.closing == 1 && events.closed == 2 && !wb_is_open(value));
        wb_destroy(value);

        NSView* host = [[NSView alloc] initWithFrame:NSMakeRect(0, 0, 320, 240)];
        value = wb_create((__bridge void*)host, "Embedded", 320, 240, 0, 1, "", callback, &events);
        assert(value && !wb_window_action(value, 1, 0));
        wb_destroy(value);
    }
}
