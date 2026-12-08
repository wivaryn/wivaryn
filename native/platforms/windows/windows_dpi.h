#pragma once
#include <windows.h>

// Only the window being created/operated on changes DPI context; the host keeps its defaults.
struct DpiScope {
    DPI_AWARENESS_CONTEXT previous = nullptr;
    explicit DpiScope(HWND parent = nullptr) {
        previous = SetThreadDpiAwarenessContext(parent
            ? GetWindowDpiAwarenessContext(parent) : DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    }
    ~DpiScope() { if (previous) SetThreadDpiAwarenessContext(previous); }
    DpiScope(const DpiScope&) = delete;
    DpiScope& operator=(const DpiScope&) = delete;
};
