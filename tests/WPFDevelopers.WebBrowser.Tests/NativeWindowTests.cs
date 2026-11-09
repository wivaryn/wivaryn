using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using Xunit;

namespace WPFDevelopers.WebBrowser.Tests;

public sealed partial class NativeWindowTests
{
    [NativeFact]
    public void WindowThemeCanReturnToSystemSchemeAfterAnExplicitOverride() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        view.Error += (_, error) => throw new InvalidOperationException(error);
        string? scheme = null;
        view.MessageReceived += (_, text) => scheme = text;
        view.SetWindowTheme(false, 0xFCFBF9, followSystem: true);
        view.NavigateToHtml("""
            <!doctype html><script>
            const report = () => window.external.sendMessage(
                String(matchMedia('(prefers-color-scheme: dark)').matches));
            matchMedia('(prefers-color-scheme: dark)').addEventListener('change', report);
            report();
            </script>
            """);
        PumpUntil(view, () => scheme is "true" or "false");
        bool systemDark = scheme == "true";
        string systemScheme = scheme!;
        view.SetWindowTheme(!systemDark, 0x1E1F1D);
        PumpUntil(view, () => scheme != systemScheme);
        view.SetWindowTheme(systemDark, 0xFCFBF9, followSystem: true);
        PumpUntil(view, () => scheme == systemScheme);
    });

    [NativeFact]
    public void WindowThemeRejectsWrongThreadEmbeddedAndClosedWindows() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        Task.Run(() => Assert.Throws<InvalidOperationException>(() => view.SetWindowTheme(true, 0x1E1F1D)))
            .GetAwaiter().GetResult();
        using (var embedded = BrowserView.CreateEmbedded(view.NativeHandle))
            Assert.Throws<PlatformNotSupportedException>(() => embedded.SetWindowTheme(true, 0x1E1F1D));
        view.Close();
        Assert.Throws<InvalidOperationException>(() => view.SetWindowTheme(true, 0x1E1F1D));
        view.Dispose();
        Assert.Throws<ObjectDisposedException>(() => view.SetWindowTheme(true, 0x1E1F1D));
    });

    [NativeFact]
    public void WindowThemeUpdatesNativeBackgroundAndBrowserSchemeWithoutReloading() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView(new BrowserOptions { UseCustomTitleBar = true });
        view.Error += (_, error) => throw new InvalidOperationException(error);
        view.ProcessFailed += (_, error) => throw new InvalidOperationException(error);
        Assert.Throws<ArgumentOutOfRangeException>(() => view.SetWindowTheme(true, 0x1000000));
        view.SetWindowTheme(false, 0x1E1F1D);
        var messages = new HashSet<string>();
        int navigations = 0;
        view.MessageReceived += (_, text) => messages.Add(text);
        view.NavigationCompleted += (_, _) => navigations++;
        view.NavigateToHtml("""
            <!doctype html><style>html,body{background:transparent;color-scheme:only light}</style><input id="draft">
            <script>
            document.getElementById('draft').value = 'unsaved draft';
            const report = () => {
                if (window.applyPageTheme)
                    document.documentElement.style.background =
                        matchMedia('(prefers-color-scheme: dark)').matches ? '#1e1f1d' : '#fcfbf9';
                if (document.hidden) window.external.sendMessage('hidden');
                else requestAnimationFrame(() => requestAnimationFrame(() =>
                    window.external.sendMessage([
                        matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light',
                        document.getElementById('draft').value
                    ].join('|'))));
            };
            matchMedia('(prefers-color-scheme: dark)').addEventListener('change', report);
            document.addEventListener('visibilitychange', report);
            report();
            </script>
            """);
        PumpUntil(view, () => messages.Contains("light|unsaved draft"));
        // Verify the WebView backing color before applying the page's own opaque theme.
        VerifyPaintedBackground(view, 0x1D1F1Eu);
        view.ExecuteJavaScript("window.applyPageTheme = true");
        foreach (bool dark in new[] { true, false, true })
        {
            uint rgb = dark ? 0x1E1F1Du : 0xFCFBF9u;
            uint pixel = dark ? 0x1D1F1Eu : 0xF9FBFCu;
            messages.Clear();
            view.SetWindowTheme(dark, rgb);
            view.ExecuteJavaScript("report()");
            PumpUntil(view, () => messages.Contains($"{(dark ? "dark" : "light")}|unsaved draft"));
            VerifyPaintedBackground(view, pixel);
            VerifyHostBackground(view, pixel);
            view.Maximize();
            for (int cycle = 0; cycle < 4; cycle++)
            {
                messages.Clear();
                view.Minimize();
                PumpUntil(view, () => messages.Contains("hidden"));
                SendMessage(view.NativeHandle, 0x0112, 0xF120, 0);
                PumpUntil(view, () => messages.Contains($"{(dark ? "dark" : "light")}|unsaved draft"));
                VerifyPaintedBackground(view, pixel);
            }
            Assert.Equal(1, navigations);
        }
    });

    private static void VerifyHostBackground(BrowserView view, uint expectedPixel)
    {
        nint screen = GetDC(0);
        Assert.NotEqual(0, screen);
        nint dc = CreateCompatibleDC(screen);
        Assert.NotEqual(0, dc);
        nint bitmap = CreateCompatibleBitmap(screen, 32, 32);
        Assert.NotEqual(0, bitmap);
        nint original = SelectObject(dc, bitmap);
        try
        {
            Assert.NotEqual(0, SendMessage(view.NativeHandle, 0x0014, (nuint)dc, 0));
            Assert.Equal(expectedPixel, GetPixel(dc, 20, 20));
        }
        finally
        {
            SelectObject(dc, original);
            Assert.True(DeleteObject(bitmap));
            Assert.True(DeleteDC(dc));
            Assert.Equal(1, ReleaseDC(0, screen));
        }
    }

    [NativeFact]
    public void ActivationRepairsStaleControllerVisibilityWithoutReloadingTheDocument() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView(new BrowserOptions { UseCustomTitleBar = true });
        var messages = new HashSet<string>();
        int navigations = 0;
        view.MessageReceived += (_, text) => { Console.WriteLine($"Render probe: {text}"); messages.Add(text); };
        view.NavigationCompleted += (_, _) => navigations++;
        view.NavigateToHtml("""
            <!doctype html><html style="background:#20b060"><body>
            <input id="draft" value="unsaved draft">
            <script>
            window.documentIdentity = 'original';
            window.external.sendMessage('loaded:' + document.visibilityState);
            const report = () => {
                if (document.hidden) window.external.sendMessage('hidden');
                else requestAnimationFrame(() => requestAnimationFrame(() => {
                    if (window.documentIdentity === 'original' && document.getElementById('draft').value === 'unsaved draft')
                        window.external.sendMessage('paint');
                }));
            };
            document.addEventListener('visibilitychange', report);
            report();
            </script></body></html>
            """);
        PumpUntil(view, () => messages.Contains("paint"));
        foreach (var (message, parameter) in new (uint, nuint)[] { (0x0006, 1), (0x0218, 0x12), (0x007E, 0) })
        {
            messages.Clear();
            // Model a late visibility notification while the HWND itself is already restored.
            SendMessage(view.NativeHandle, 0x0018, 0, 0);
            PumpUntil(view, () => messages.Contains("hidden"));
            SendMessage(view.NativeHandle, message, parameter, 0);
            PumpUntil(view, () => messages.Contains("paint"));
            VerifyPaintedBackground(view);
        }
        Assert.Equal(1, navigations);
    });

    [NativeFact]
    public void IdleMinimizedAndTrayHiddenWindowsResumePaintingWithoutLosingDrafts() => VerifyBackgroundRestore(70);

    [NativeFact]
    public void RapidMinimizedAndTrayHiddenWindowsResumePaintingWithoutLosingDrafts() => VerifyBackgroundRestore(0);

    [NativeFact]
    public void MaximizedMinimizedWindowsResumePaintingAtMaximizedSize() => VerifyBackgroundRestore(0, maximized: true);

    private static void VerifyBackgroundRestore(int idleSeconds, bool maximized = false) => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView(new BrowserOptions { UseCustomTitleBar = true, CenterOnCursorScreen = true });
        var messages = new HashSet<string>();
        int navigations = 0;
        view.MessageReceived += (_, text) => messages.Add(text);
        view.NavigationCompleted += (_, _) => navigations++;
        view.NavigateToHtml("""
            <!doctype html><html style="background:#20b060"><body><input id="draft">
            <script>
            document.getElementById('draft').value = 'unsaved draft';
            const report = () => {
                if (document.hidden) window.external.sendMessage('hidden');
                else requestAnimationFrame(() => requestAnimationFrame(() => {
                    if (document.getElementById('draft').value === 'unsaved draft')
                        window.external.sendMessage('paint');
                }));
            };
            document.addEventListener('visibilitychange', report);
            report();
            </script></body></html>
            """);
        PumpUntil(view, () => messages.Contains("paint"));
        var monitors = new List<nint>();
        MonitorEnumProc collect = (monitor, _, _, _) => { monitors.Add(monitor); return true; };
        if (maximized) Assert.True(EnumDisplayMonitors(0, 0, collect, 0));
        else monitors.Add(0);
        Assert.NotEmpty(monitors);
        foreach (nint target in monitors)
        {
            if (maximized)
            {
                view.Restore();
                nint previous = SetThreadDpiAwarenessContext(-4);
                Assert.NotEqual(0, previous);
                try
                {
                    var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                    Assert.True(GetMonitorInfo(target, ref monitor));
                    Assert.True(SetWindowPos(view.NativeHandle, 0, monitor.Work.Left + 20, monitor.Work.Top + 20,
                        800, 600, 0x14));
                }
                finally { Assert.NotEqual(0, SetThreadDpiAwarenessContext(previous)); }
                view.Maximize();
            }
            for (int cycle = 0; cycle < (maximized ? 12 : 4); cycle++)
            {
                messages.Clear();
                view.Minimize();
                if (cycle % 2 == 1) view.Hide();
                PumpUntil(view, () => messages.Contains("hidden"));
                if (cycle < 2 && idleSeconds > 0)
                {
                    var idle = System.Diagnostics.Stopwatch.StartNew();
                    PumpUntil(view, () => idle.Elapsed >= TimeSpan.FromSeconds(idleSeconds), seconds: idleSeconds + 10);
                }
                if (cycle % 2 == 0)
                    SendMessage(view.NativeHandle, 0x0112, 0xF120, 0); // Taskbar/system SC_RESTORE.
                else
                    view.Show(); // Tray restores a hidden, minimized window.
                Assert.Equal(maximized ? BrowserWindowState.Maximized : BrowserWindowState.Normal, view.WindowState);
                PumpUntil(view, () => messages.Contains("paint"));
                if (maximized) VerifyMaximizedClientArea(view, target);
                VerifyPaintedBackground(view);
                Console.WriteLine($"Monitor {target}, restore cycle {cycle + 1}: frame painted, draft retained, navigations={navigations}.");
                Assert.Equal(1, navigations);
            }
        }
    });

    private static void PumpUntil(BrowserView view, Func<bool> complete, int seconds = 15)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (!complete() && elapsed.Elapsed < TimeSpan.FromSeconds(seconds))
        {
            Assert.Equal(1, NativeMethods.Poll(0, 1));
            view.ProcessEvents();
        }
        Assert.True(complete(), $"Native browser did not reach the expected rendering state within {seconds}s.");
    }

    private static bool HasPaintedBackground(BrowserView view, uint expectedPixel, out uint actualPixel)
    {
        nint previous = SetThreadDpiAwarenessContext(-4);
        Assert.NotEqual(0, previous);
        try { return HasPaintedBackgroundAtPhysicalCoordinates(view, expectedPixel, out actualPixel); }
        finally { Assert.NotEqual(0, SetThreadDpiAwarenessContext(previous)); }
    }

    private static bool HasPaintedBackgroundAtPhysicalCoordinates(BrowserView view, uint expectedPixel, out uint actualPixel)
    {
        actualPixel = uint.MaxValue;
        Assert.True(GetClientRect(view.NativeHandle, out Rect bounds));
        var origin = new Point();
        Assert.True(ClientToScreen(view.NativeHandle, ref origin));
        if (GetAncestor(WindowFromPoint(new Point { X = origin.X + bounds.Right / 2,
            Y = origin.Y + bounds.Bottom / 2 }), 2) != view.NativeHandle) return false;
        nint dc = GetDC(0);
        Assert.NotEqual(0, dc);
        try
        {
            for (int x = 1; x <= 3; x++)
            for (int y = 1; y <= 3; y++)
            {
                actualPixel = GetPixel(dc, origin.X + bounds.Right * x / 4, origin.Y + bounds.Bottom * y / 4);
                if (actualPixel != expectedPixel)
                    return false;
            }
            return true;
        }
        finally { Assert.Equal(1, ReleaseDC(0, dc)); }
    }

    private static void VerifyPaintedBackground(BrowserView view, uint expectedPixel = 0x0060B020u)
    {
        // Keep this synthetic window topmost until disposal; demoting between cycles races restore animations.
        Assert.True(SetWindowPos(view.NativeHandle, -1, 0, 0, 0, 0, 0x13));
        uint actual = uint.MaxValue;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(15))
        {
            Assert.Equal(1, NativeMethods.Poll(0, 1));
            view.ProcessEvents();
            if (HasPaintedBackground(view, expectedPixel, out actual)) return;
            Thread.Sleep(10);
        }
        Assert.Fail($"Expected desktop pixel 0x{expectedPixel:X8}, actual 0x{actual:X8} (FFFFFFFF means window is covered).");
    }

    private static void VerifyMaximizedClientArea(BrowserView view, nint target)
    {
        nint previous = SetThreadDpiAwarenessContext(-4);
        Assert.NotEqual(0, previous);
        try
        {
            var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            Assert.True(GetMonitorInfo(target, ref monitor));
            Assert.True(GetClientRect(view.NativeHandle, out Rect client));
            var origin = new Point();
            Assert.True(ClientToScreen(view.NativeHandle, ref origin));
            Assert.Equal(target, MonitorFromWindow(view.NativeHandle, 2));
            Assert.Equal(monitor.Work.Left, origin.X);
            Assert.Equal(monitor.Work.Top, origin.Y);
            Assert.Equal(monitor.Work.Right, origin.X + client.Right);
            Assert.Equal(monitor.Work.Bottom, origin.Y + client.Bottom);
        }
        finally { Assert.NotEqual(0, SetThreadDpiAwarenessContext(previous)); }
    }

    [NativeFact]
    public void StandaloneDpiIsPerMonitorV2WithoutChangingHostDefaults() => NativeLifecycleTests.RunSta(() =>
    {
        nint original = SetThreadDpiAwarenessContext(-1);
        Assert.NotEqual(0, original);
        try
        {
            using var view = new BrowserView();
            Assert.True(AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), -1));
            Assert.True(AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(view.NativeHandle), -4));
            Assert.True(view.SupportsWindowManagement);
            bool complete = false;
            view.NavigationCompleted += (_, _) =>
                view.ExecuteJavaScript("window.external.sendMessage(String(window.devicePixelRatio));");
            view.MessageReceived += (_, text) =>
            {
                Assert.Equal(GetDpiForWindow(view.NativeHandle) / 96.0,
                    double.Parse(text, CultureInfo.InvariantCulture), 2);
                complete = true;
                view.Close();
            };
            view.NavigateToHtml("<!doctype html><p>DPI test</p>");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            view.Run(timeout.Token);
            Assert.True(complete);
            Assert.True(AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), -1));
        }
        finally { Assert.NotEqual(0, SetThreadDpiAwarenessContext(original)); }
    });

    [NativeFact]
    public void EmbeddedDpiFollowsParentAndWindowApisAreRejected() => NativeLifecycleTests.RunSta(() =>
    {
        nint original = SetThreadDpiAwarenessContext(-1);
        Assert.NotEqual(0, original);
        nint parent = CreateWindowEx(0, "STATIC", "DPI parent", 0x00CF0000, 0, 0, 300, 200, 0, 0, 0, 0);
        Assert.NotEqual(0, parent);
        try
        {
            Assert.NotEqual(0, SetThreadDpiAwarenessContext(-4));
            using var embedded = BrowserView.CreateEmbedded(parent);
            Assert.True(AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), -4));
            Assert.True(AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(embedded.NativeHandle),
                GetWindowDpiAwarenessContext(parent)));
            Assert.False(embedded.SupportsWindowManagement);
            Assert.Throws<PlatformNotSupportedException>(embedded.Maximize);
            Assert.Throws<PlatformNotSupportedException>(embedded.CenterOnCursorScreen);
            Assert.Throws<PlatformNotSupportedException>(() =>
                embedded.Closing += (_, _) => { });
        }
        finally
        {
            Assert.True(DestroyWindow(parent));
            Assert.NotEqual(0, SetThreadDpiAwarenessContext(original));
        }
    });

    [NativeFact]
    public void CustomFrameAndDpiChangedBoundsUsePhysicalPixels() => NativeLifecycleTests.RunSta(() =>
    {
        nint original = SetThreadDpiAwarenessContext(-4);
        Assert.NotEqual(0, original);
        try
        {
            using var view = new BrowserView(new BrowserOptions { UseCustomTitleBar = true });
            nint window = view.NativeHandle;
            Assert.True(GetWindowRect(window, out Rect bounds));
            Assert.True(GetClientRect(window, out Rect client));
            Assert.Equal(bounds.Right - bounds.Left, client.Right);
            Assert.Equal(bounds.Bottom - bounds.Top, client.Bottom);
            var suggested = new Rect
            {
                Left = bounds.Left + 12, Top = bounds.Top + 12,
                Right = bounds.Right + 36, Bottom = bounds.Bottom + 36
            };
            nint pointer = Marshal.AllocHGlobal(Marshal.SizeOf<Rect>());
            try
            {
                Marshal.StructureToPtr(suggested, pointer, false);
                uint dpi = GetDpiForWindow(window);
                SendMessage(window, 0x02E0, (nuint)(dpi | (dpi << 16)), pointer);
                Assert.True(GetWindowRect(window, out Rect actual));
                Assert.Equal(suggested, actual);
                Assert.True(GetClientRect(window, out client));
                Assert.Equal(actual.Right - actual.Left, client.Right);
                Assert.Equal(actual.Bottom - actual.Top, client.Bottom);
            }
            finally { Marshal.FreeHGlobal(pointer); }
        }
        finally { Assert.NotEqual(0, SetThreadDpiAwarenessContext(original)); }
    });

    [NativeFact]
    public void WindowOperationsAndStateEventsPreserveLifecycle() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        int transitions = 0;
        view.WindowStateChanged += (_, _) => { transitions++; };
        Assert.Equal(BrowserWindowState.Normal, view.WindowState);
        view.Maximize();
        Assert.Equal(BrowserWindowState.Maximized, view.WindowState);
        Assert.Throws<InvalidOperationException>(view.CenterOnCursorScreen);
        view.Hide();
        Assert.False(IsWindowVisible(view.NativeHandle));
        Assert.True(view.IsOpen);
        view.Show();
        Assert.Equal(BrowserWindowState.Maximized, view.WindowState);
        view.Restore();
        Assert.Equal(BrowserWindowState.Normal, view.WindowState);
        view.Minimize();
        Assert.Equal(BrowserWindowState.Minimized, view.WindowState);
        Assert.Throws<InvalidOperationException>(view.CenterOnCursorScreen);
        view.Show();
        Assert.Equal(BrowserWindowState.Normal, view.WindowState);
        view.ProcessEvents();
        Assert.True(transitions >= 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => view.BeginResize((BrowserResizeEdge)0));
        Assert.Throws<ArgumentException>(() => view.SetWindowIcon("bad\0path"));
        Assert.Throws<InvalidOperationException>(() => view.SetWindowIcon(
            Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.ico")));
        view.Close();
        Assert.Throws<InvalidOperationException>(view.Show);
        Assert.Throws<InvalidOperationException>(view.CenterOnCursorScreen);
    });

    [NativeFact]
    public void StartupCenteringCreatesWindowOnTargetMonitorBeforeFirstActivation() => NativeLifecycleTests.RunSta(() =>
    {
        nint original = SetThreadDpiAwarenessContext(-4);
        Assert.NotEqual(0, original);
        Assert.True(GetCursorPos(out var savedCursor));
        try
        {
            var monitors = new List<nint>();
            MonitorEnumProc collect = (monitor, _, _, _) => { monitors.Add(monitor); return true; };
            Assert.True(EnumDisplayMonitors(0, 0, collect, 0));
            Assert.NotEmpty(monitors);
            foreach (nint target in monitors)
            {
                var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                Assert.True(GetMonitorInfo(target, ref monitor));
                var work = monitor.Work;
                Assert.True(SetCursorPos((work.Left + work.Right) / 2, (work.Top + work.Bottom) / 2));
                Assert.True(GetCursorPos(out var cursor));
                Assert.Equal(target, MonitorFromPoint(cursor, 2));
                foreach (nint context in new nint[] { -1, -2, -4 })
                foreach (bool customChrome in new[] { false, true })
                {
                    int requestedWidth = customChrome ? work.Right - work.Left + 200 : 1080;
                    int requestedHeight = customChrome ? work.Bottom - work.Top + 200 : 720;
                    int width = Math.Min(requestedWidth, (work.Right - work.Left) * 9 / 10);
                    int height = Math.Min(requestedHeight, (work.Bottom - work.Top) * 9 / 10);
                    var expected = new Rect
                    {
                        Left = work.Left + (work.Right - work.Left - width) / 2,
                        Top = work.Top + (work.Bottom - work.Top - height) / 2
                    };
                    expected.Right = expected.Left + width;
                    expected.Bottom = expected.Top + height;
                    string title = $"Startup centering {Guid.NewGuid():N}";
                    Rect? created = null;
                    var activated = new List<Rect>();
                    nint targetWindow = 0;
                    Exception? hookFailure = null;
                    CbtProc observe = (code, window, data) =>
                    {
                        try
                        {
                            if (code == 3) // HCBT_CREATEWND, before the window can be shown.
                            {
                                var creation = Marshal.PtrToStructure<CreateStruct>(Marshal.ReadIntPtr(data));
                                if (creation.Name.ToInt64() > 65535 && Marshal.PtrToStringUni(creation.Name) == title)
                                {
                                    targetWindow = window;
                                    created = new Rect
                                    {
                                        Left = creation.X, Top = creation.Y,
                                        Right = creation.X + creation.Width, Bottom = creation.Y + creation.Height
                                    };
                                }
                            }
                            if (code == 5 && window == targetWindow) // HCBT_ACTIVATE, before activation.
                            {
                                nint previous = SetThreadDpiAwarenessContext(-4);
                                Assert.NotEqual(0, previous);
                                try
                                {
                                    Assert.True(GetWindowRect(window, out var bounds));
                                    activated.Add(bounds);
                                }
                                finally { Assert.NotEqual(0, SetThreadDpiAwarenessContext(previous)); }
                            }
                        }
                        catch (Exception exception) { hookFailure = exception; }
                        return CallNextHookEx(0, code, window, data);
                    };
                    nint hook = SetWindowsHookEx(5, observe, 0, GetCurrentThreadId());
                    Assert.NotEqual(0, hook);
                    try
                    {
                        Assert.NotEqual(0, SetThreadDpiAwarenessContext(context));
                        using var view = new BrowserView(new BrowserOptions
                        {
                            Title = title, Width = requestedWidth, Height = requestedHeight,
                            UseCustomTitleBar = customChrome, CenterOnCursorScreen = true
                        });
                        Assert.True(AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), context));
                        Assert.NotEqual(0, SetThreadDpiAwarenessContext(-4));
                        Assert.Null(hookFailure);
                        Assert.True(created.HasValue, "The startup HWND creation was not observed.");
                        Assert.Equal(expected, created.Value);
                        Assert.NotEmpty(activated);
                        Assert.All(activated, bounds => Assert.True(
                            expected.Left == bounds.Left && expected.Top == bounds.Top &&
                            expected.Right == bounds.Right && expected.Bottom == bounds.Bottom,
                            $"First activation bounds ({bounds.Left},{bounds.Top},{bounds.Right},{bounds.Bottom}), " +
                            $"expected ({expected.Left},{expected.Top},{expected.Right},{expected.Bottom}), " +
                            $"host context {context}, custom chrome {customChrome}."));
                        Assert.Equal(target, MonitorFromWindow(view.NativeHandle, 2));
                        Assert.True(GetWindowRect(view.NativeHandle, out var final));
                        Assert.Equal(expected, final);
                        Assert.True(IsWindowVisible(view.NativeHandle));
                    }
                    finally
                    {
                        Assert.NotEqual(0, SetThreadDpiAwarenessContext(-4));
                        Assert.True(UnhookWindowsHookEx(hook));
                        GC.KeepAlive(observe);
                    }
                }
            }
        }
        finally
        {
            Assert.True(SetCursorPos(savedCursor.X, savedCursor.Y));
            Assert.NotEqual(0, SetThreadDpiAwarenessContext(original));
        }
    });

    [NativeFact]
    public void CursorMonitorCenteringPreservesPhysicalBoundsAcrossDpiTransitions() => NativeLifecycleTests.RunSta(() =>
    {
        nint original = SetThreadDpiAwarenessContext(-4);
        Assert.NotEqual(0, original);
        Assert.True(GetCursorPos(out var savedCursor));
        try
        {
            var monitors = new List<nint>();
            MonitorEnumProc collect = (monitor, _, _, _) => { monitors.Add(monitor); return true; };
            Assert.True(EnumDisplayMonitors(0, 0, collect, 0));
            Assert.NotEmpty(monitors);
            foreach (bool customChrome in new[] { false, true })
            {
                using var view = new BrowserView(new BrowserOptions
                {
                    Width = 1080, Height = 720, UseCustomTitleBar = customChrome
                });
                if (!customChrome) view.Hide();
                foreach (nint target in monitors.Concat(monitors.AsEnumerable().Reverse()))
                {
                    var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                    Assert.True(GetMonitorInfo(target, ref monitor));
                    var work = monitor.Work;
                    Assert.True(SetCursorPos((work.Left + work.Right) / 2, (work.Top + work.Bottom) / 2));
                    Assert.True(GetCursorPos(out var cursor));
                    Assert.Equal(target, MonitorFromPoint(cursor, 2));
                    Assert.True(GetWindowRect(view.NativeHandle, out var before));
                    int width = Math.Min(before.Right - before.Left, Math.Max(1, (work.Right - work.Left) * 9 / 10));
                    int height = Math.Min(before.Bottom - before.Top, Math.Max(1, (work.Bottom - work.Top) * 9 / 10));
                    var expected = new Rect
                    {
                        Left = work.Left + (work.Right - work.Left - width) / 2,
                        Top = work.Top + (work.Bottom - work.Top - height) / 2
                    };
                    expected.Right = expected.Left + width;
                    expected.Bottom = expected.Top + height;
                    foreach (nint context in new nint[] { -1, -2, -4 })
                    {
                        Assert.NotEqual(0, SetThreadDpiAwarenessContext(context));
                        try
                        {
                            view.CenterOnCursorScreen();
                            Assert.True(AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), context));
                        }
                        finally { Assert.NotEqual(0, SetThreadDpiAwarenessContext(-4)); }
                        Assert.Equal(target, MonitorFromWindow(view.NativeHandle, 2));
                        Assert.True(GetWindowRect(view.NativeHandle, out var actual));
                        Assert.Equal(expected, actual);
                        Assert.Equal(customChrome, IsWindowVisible(view.NativeHandle));
                    }
                    bool pageReady = false;
                    EventHandler<string> navigated = (_, _) => view.ExecuteJavaScript("""
                        const report = () => window.external.sendMessage('center-ready');
                        if (document.hidden) report(); else requestAnimationFrame(report);
                        """);
                    EventHandler<string> ready = (_, text) =>
                    {
                        Assert.Equal("center-ready", text);
                        pageReady = true;
                        BrowserApplication.Exit();
                    };
                    view.NavigationCompleted += navigated;
                    view.MessageReceived += ready;
                    try
                    {
                        view.NavigateToHtml("<!doctype html><p>Centered window</p>");
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                        BrowserApplication.Run(timeout.Token);
                        Assert.True(pageReady);
                        Assert.True(GetWindowRect(view.NativeHandle, out var afterNavigation));
                        Assert.Equal(expected, afterNavigation);
                    }
                    finally
                    {
                        view.NavigationCompleted -= navigated;
                        view.MessageReceived -= ready;
                    }
                    Console.WriteLine($"Centered on ({work.Left},{work.Top},{work.Right},{work.Bottom}), " +
                        $"DPI {GetDpiForWindow(view.NativeHandle)}, custom chrome {customChrome}.");
                }
            }
        }
        finally
        {
            Assert.True(SetCursorPos(savedCursor.X, savedCursor.Y));
            Assert.NotEqual(0, SetThreadDpiAwarenessContext(original));
        }
    });

    [NativeFact]
    public void CursorMonitorCenteringShrinksOversizedWindowsToWorkArea() => NativeLifecycleTests.RunSta(() =>
    {
        nint original = SetThreadDpiAwarenessContext(-4);
        Assert.NotEqual(0, original);
        try
        {
            Assert.True(GetCursorPos(out var cursor));
            var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            Assert.True(GetMonitorInfo(MonitorFromPoint(cursor, 2), ref monitor));
            using var view = new BrowserView(new BrowserOptions
            {
                Width = monitor.Work.Right - monitor.Work.Left,
                Height = monitor.Work.Bottom - monitor.Work.Top,
                UseCustomTitleBar = true
            });
            view.CenterOnCursorScreen();
            Assert.True(GetWindowRect(view.NativeHandle, out var bounds));
            int width = (monitor.Work.Right - monitor.Work.Left) * 9 / 10;
            int height = (monitor.Work.Bottom - monitor.Work.Top) * 9 / 10;
            Assert.Equal(width, bounds.Right - bounds.Left);
            Assert.Equal(height, bounds.Bottom - bounds.Top);
            Assert.Equal(monitor.Work.Left + (monitor.Work.Right - monitor.Work.Left - width) / 2, bounds.Left);
            Assert.Equal(monitor.Work.Top + (monitor.Work.Bottom - monitor.Work.Top - height) / 2, bounds.Top);
        }
        finally { Assert.NotEqual(0, SetThreadDpiAwarenessContext(original)); }
    });

    [NativeFact]
    public void NativeClosingCanBeCancelledButExplicitCloseAlwaysCloses() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        int requests = 0;
        EventHandler<CancelEventArgs> handler = (_, args) =>
        {
            requests++;
            args.Cancel = true;
            view.Hide();
        };
        view.Closing += handler;
        SendMessage(view.NativeHandle, 0x0010, 0, 0);
        Assert.True(view.IsOpen);
        view.ProcessEvents();
        Assert.Equal(1, requests);
        Assert.False(IsWindowVisible(view.NativeHandle));
        view.Show();
        SendMessage(view.NativeHandle, 0x0112, 0xF060, 0);
        view.ProcessEvents();
        Assert.Equal(2, requests);
        view.Close();
        Assert.False(view.IsOpen);
        Assert.Equal(2, requests);
        view.Closing -= handler;
    });

    [NativeFact]
    public void UncancelledCloseAndUnsubscriptionRestoreNormalCloseBehavior() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        EventHandler<CancelEventArgs> handler = (_, _) => { };
        view.Closing += handler;
        SendMessage(view.NativeHandle, 0x0010, 0, 0);
        view.ProcessEvents();
        Assert.False(view.IsOpen);
        using var other = new BrowserView();
        other.Closing += handler;
        other.Closing -= handler;
        SendMessage(other.NativeHandle, 0x0010, 0, 0);
        Assert.False(other.IsOpen);
    });

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { internal int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { internal int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        internal int Size;
        internal Rect Monitor, Work;
        internal uint Flags;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct CreateStruct
    {
        internal nint Parameters, Instance, Menu, Parent;
        internal int Height, Width, Y, X, Style;
        internal nint Name, Class;
        internal uint ExtendedStyle;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint CbtProc(int code, nint window, nint data);
    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    private static extern nint SetWindowsHookEx(int type, CbtProc callback, nint module, uint thread);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWindowsHookEx(nint hook);
    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hook, int code, nint window, nint data);
    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool MonitorEnumProc(nint monitor, nint dc, nint bounds, nint data);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorEnumProc callback, nint data);
    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(Point point, uint flags);
    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint flags);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out Point point);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetCursorPos(int x, int y);

    [LibraryImport("user32.dll")]
    private static partial nint GetThreadDpiAwarenessContext();
    [LibraryImport("user32.dll")]
    private static partial nint GetWindowDpiAwarenessContext(nint window);
    [LibraryImport("user32.dll")]
    private static partial nint SetThreadDpiAwarenessContext(nint context);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AreDpiAwarenessContextsEqual(nint first, nint second);
    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);
    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);
    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);
    [LibraryImport("gdi32.dll")]
    private static partial uint GetPixel(nint dc, int x, int y);
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleBitmap(nint dc, int width, int height);
    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint value);
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint value);
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ClientToScreen(nint window, ref Point point);
    [LibraryImport("user32.dll")]
    private static partial nint WindowFromPoint(Point point);
    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint window, uint flags);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Rect bounds);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out Rect bounds);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, uint message, nuint wparam, nint lparam);
    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint extended, string className, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
}
