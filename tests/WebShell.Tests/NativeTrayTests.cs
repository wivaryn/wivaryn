using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

namespace WPFDevelopers.WebBrowser.Tests;

public sealed partial class NativeTrayTests
{
    [NativeFact]
    public void DoubleClicksAreQueuedOnceAndSurviveMenuReplacement() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        int clicks = 0;
        int thread = Environment.CurrentManagedThreadId;
        tray.DoubleClick += (sender, args) =>
        {
            Assert.Same(tray, sender);
            Assert.Same(EventArgs.Empty, args);
            Assert.Equal(thread, Environment.CurrentManagedThreadId);
            clicks++;
        };
        tray.SetMenu([new TrayMenuItem("Original")]);
        var window = FindTrayWindow();
        SendMessage(window, 0x8000 + 71, 0, 0x0201); // WM_LBUTTONDOWN
        SendMessage(window, 0x8000 + 71, 0, 0x0400); // NIN_SELECT
        Assert.Equal(0, FindThreadWindow("#32768"));
        SendMessage(window, 0x8000 + 71, 0, 0x0203); // WM_LBUTTONDBLCLK
        SendMessage(window, 0x8000 + 71, 0, 0x0400);
        SendMessage(window, 0x0113, 71, 0); // A stale timer must not open a menu.
        Assert.Equal(0, clicks);
        tray.SetMenu([new TrayMenuItem("Replacement")]);
        tray.ProcessEvents();
        Assert.Equal(1, clicks);
        tray.ProcessEvents();
        Assert.Equal(1, clicks);
    });

    [NativeFact]
    public void DoubleClickSubscriptionPreservesSingleRightAndKeyboardMenus() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        tray.SetMenu([new TrayMenuItem("Open")]);
        EventHandler handler = (_, _) => { };
        tray.DoubleClick += handler;
        var window = FindTrayWindow();
        long? openedAt = null;
        var elapsed = Stopwatch.StartNew();
        TimerProc observe = (_, _, _, _) =>
        {
            if (FindThreadWindow("#32768") != 0)
            {
                openedAt = elapsed.ElapsedMilliseconds;
                EndMenu();
            }
        };
        var timerId = SetTimer(window, 1, 10, observe);
        Assert.NotEqual((nuint)0, timerId);
        try
        {
            SendMessage(window, 0x8000 + 71, 0, 0x0400);
            Assert.Null(openedAt);
            while (openedAt is null && elapsed.ElapsedMilliseconds < GetDoubleClickTime() + 3000)
                Assert.Equal(1, NativeMethods.Poll(0, 1));
        }
        finally { KillTimer(window, timerId); GC.KeepAlive(observe); }
        Assert.NotNull(openedAt);
        Assert.True(openedAt >= GetDoubleClickTime());
        void CloseMenu()
        {
            try { Assert.NotEqual(0, FindThreadWindow("#32768")); }
            finally { EndMenu(); }
        }
        SendMessage(window, 0x8000 + 71, 0, 0x0400);
        DuringOpenMenu(CloseMenu);
        SendMessage(window, 0x0113, 71, 0);
        SendMessage(window, 0x8000 + 71, 0, 0x0400);
        DuringOpenMenu(CloseMenu, notification: 0x0401); // NIN_KEYSELECT
        SendMessage(window, 0x0113, 71, 0);
        tray.DoubleClick -= handler;
        DuringOpenMenu(CloseMenu, notification: 0x0400);
    });

    [NativeFact]
    public void RemovingLastDoubleClickHandlerCancelsPendingMenu() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        tray.SetMenu([new TrayMenuItem("Open")]);
        int clicks = 0;
        EventHandler first = (_, _) => clicks++;
        EventHandler second = (_, _) => clicks += 10;
        tray.DoubleClick += first;
        tray.DoubleClick += second;
        tray.DoubleClick -= first;
        var window = FindTrayWindow();
        SendMessage(window, 0x8000 + 71, 0, 0x0203);
        tray.ProcessEvents();
        Assert.Equal(10, clicks);
        SendMessage(window, 0x8000 + 71, 0, 0x0201);
        SendMessage(window, 0x8000 + 71, 0, 0x0400);
        tray.DoubleClick -= second;
        SendMessage(window, 0x0113, 71, 0);
        SendMessage(window, 0x8000 + 71, 0, 0x0203);
        tray.ProcessEvents();
        Assert.Equal(10, clicks);
    });

    [NativeFact]
    public void DoubleClickHandlerExceptionsAndDisposalStayOnManagedThread() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        EventHandler throwing = (_, _) => throw new InvalidOperationException("double-click-fault");
        tray.DoubleClick += throwing;
        var window = FindTrayWindow();
        SendMessage(window, 0x8000 + 71, 0, 0x0203);
        Assert.Equal("double-click-fault", Assert.Throws<InvalidOperationException>(tray.ProcessEvents).Message);
        tray.DoubleClick -= throwing;
        tray.DoubleClick += (_, _) => tray.Dispose();
        SendMessage(window, 0x8000 + 71, 0, 0x0203);
        tray.ProcessEvents();
        Assert.Throws<ObjectDisposedException>(() => tray.DoubleClick += throwing);
        Assert.Throws<ObjectDisposedException>(() => tray.DoubleClick -= throwing);
    });

    [NativeFact]
    public void TrayDpiIsPerMonitorV2WithoutChangingHostThread() => NativeLifecycleTests.RunSta(() =>
    {
        nint original = SetThreadDpiAwarenessContext(-1);
        Assert.NotEqual(0, original);
        try
        {
            using var tray = new TrayIcon();
            Assert.True(AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), -1));
            Assert.True(AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(FindTrayWindow()), -4));
        }
        finally { Assert.NotEqual(0, SetThreadDpiAwarenessContext(original)); }
    });

    [LibraryImport("user32.dll")]
    private static partial nint SetThreadDpiAwarenessContext(nint context);
    [LibraryImport("user32.dll")]
    private static partial nint GetThreadDpiAwarenessContext();
    [LibraryImport("user32.dll")]
    private static partial nint GetWindowDpiAwarenessContext(nint window);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AreDpiAwarenessContextsEqual(nint first, nint second);

    [NativeFact]
    public void ThemedMenusHaveRoundedCornersAndFollowLightAndDarkColors() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        tray.SetMenu([new TrayMenuItem("Open"), new TrayMenuItem("Quit")]);
        var owner = FindTrayWindow();
        foreach (bool dark in new[] { false, true })
        {
            tray.SetMenuTheme(dark);
            DuringOpenMenu(() =>
            {
                try
                {
                    var popup = FindThreadWindow("#32768");
                    Assert.NotEqual((nint)0, popup);
                    var menu = SendMessage(popup, 0x01E1, 0, 0);
                    Assert.True(GetMenuItemRect(owner, menu, 0, out var item));
                    int rowHeight = (int)(28 * GetDpiForWindow(owner) / 96);
                    Assert.Equal(rowHeight, item.Bottom - item.Top);
                    Assert.True(GetMenuItemRect(owner, menu, 1, out var next));
                    Assert.Equal(item.Bottom, next.Top);
                    Assert.Equal(item.Left, next.Left);
                    Assert.Equal(item.Right, next.Right);
                    Assert.True(GetWindowRect(popup, out var bounds));
                    nint region = CreateRectRgn(0, 0, 0, 0);
                    try
                    {
                        Assert.Equal(3, GetWindowRgn(popup, region)); // COMPLEXREGION, not a rectangle.
                        Assert.False(PtInRegion(region, 0, 0));
                        Assert.True(PtInRegion(region, (bounds.Right - bounds.Left) / 2, 1));
                    }
                    finally { DeleteObject(region); }
                    var point = new MenuPoint { X = item.Right - 12, Y = (item.Top + item.Bottom) / 2 };
                    Assert.True(ScreenToClient(popup, ref point));
                    nint dc = GetDC(popup);
                    try
                    {
                        uint pixel = GetPixel(dc, point.X, point.Y);
                        Assert.Equal(dark ? 0x00242726u : 0x00FFFFFFu, pixel);
                    }
                    finally { ReleaseDC(popup, dc); }
                    var info = new MenuItemInfo { Size = (uint)Marshal.SizeOf<MenuItemInfo>(), Mask = 0x20 };
                    Assert.True(GetMenuItemInfo(menu, 0, true, ref info));
                    var topLeft = new MenuPoint { X = item.Left, Y = item.Top };
                    var bottomRight = new MenuPoint { X = item.Right, Y = item.Bottom };
                    Assert.True(ScreenToClient(popup, ref topLeft));
                    Assert.True(ScreenToClient(popup, ref bottomRight));
                    dc = GetDC(popup);
                    nint drawData = Marshal.AllocHGlobal(Marshal.SizeOf<DrawItem>());
                    try
                    {
                        Marshal.StructureToPtr(new DrawItem
                        {
                            Type = 1, Action = 1, State = 1, Window = menu, DC = dc,
                            Bounds = new MenuRect
                            {
                                Left = topLeft.X, Top = topLeft.Y, Right = bottomRight.X, Bottom = bottomRight.Y
                            },
                            Data = info.Data
                        }, drawData, false);
                        SendMessage(owner, 0x002B, 0, drawData); // Draw the selected item through its real handler.
                        foreach (var corner in new[]
                        {
                            new MenuPoint { X = item.Left, Y = item.Top },
                            new MenuPoint { X = item.Right - 1, Y = item.Top },
                            new MenuPoint { X = item.Left, Y = item.Bottom - 1 },
                            new MenuPoint { X = item.Right - 1, Y = item.Bottom - 1 }
                        })
                        {
                            var pixelPoint = corner;
                            Assert.True(ScreenToClient(popup, ref pixelPoint));
                            Assert.Equal(dark ? 0x002C3130u : 0x00E7ECEEu,
                                GetPixel(dc, pixelPoint.X, pixelPoint.Y));
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(drawData);
                        ReleaseDC(popup, dc);
                    }
                }
                finally { EndMenu(); }
            });
        }
    });

    [NativeFact]
    public void ThemedSelectionsCloseBeforeDispatchWithoutSelectedRowFade() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        int opened = 0, exited = 0;
        var open = new TrayMenuItem("Open");
        var exit = new TrayMenuItem("Quit");
        open.Click += (_, _) => opened++;
        exit.Click += (_, _) => exited++;
        tray.SetMenu([open, exit]);
        var owner = FindTrayWindow();
        int expectedOpen = 0, expectedExit = 0;
        foreach (bool dark in new[] { false, true })
        foreach (uint selectionMessage in new uint[] { 0x0100, 0x0202, 0x0205 })
        {
            tray.SetMenuTheme(dark);
            for (uint index = 0; index < 2; index++)
            {
                DuringOpenMenu(() =>
                {
                    nint popup = FindThreadWindow("#32768");
                    Assert.NotEqual(0, popup);
                    nint menu = SendMessage(popup, 0x01E1, 0, 0);
                    var selection = new MenuMessage { Window = owner, Message = selectionMessage };
                    if (selectionMessage != 0x0100)
                    {
                        Assert.True(GetMenuItemRect(owner, menu, index, out var item));
                        selection.Point = new MenuPoint { X = (item.Left + item.Right) / 2, Y = (item.Top + item.Bottom) / 2 };
                    }
                    else
                    {
                        Assert.True(HiliteMenuItem(owner, menu, 0, 0x400));
                        Assert.True(HiliteMenuItem(owner, menu, 1, 0x400));
                        Assert.True(HiliteMenuItem(owner, menu, index, 0x480));
                        selection.WParam = 0x0D;
                    }
                    Assert.True(CallMsgFilter(ref selection, 2)); // MSGF_MENU: the real installed thread filter.
                });
                if (index == 0) expectedOpen++;
                else expectedExit++;
                Assert.Equal(0, FindThreadWindow("#32768"));
                Assert.Equal(0, FindThreadWindow("SysFader"));
                tray.ProcessEvents();
                Assert.True(expectedOpen == opened && expectedExit == exited,
                    $"Selection {selectionMessage:X}, index {index}, dark {dark}: " +
                    $"expected {expectedOpen}/{expectedExit}, actual {opened}/{exited}.");
                tray.ProcessEvents();
                Assert.Equal(expectedOpen, opened);
                Assert.Equal(expectedExit, exited);
            }
        }
    });

    [NativeFact]
    public void ThemedSelectionFilterLeavesDisabledItemsSubmenusAndEscapeToWindows() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        tray.SetMenuTheme(dark: true);
        tray.SetMenu([
            new TrayMenuItem("Disabled") { IsEnabled = false },
            new TrayMenuItem("Submenu") { Items = [new TrayMenuItem("Child")] }
        ]);
        var owner = FindTrayWindow();
        DuringOpenMenu(() =>
        {
            try
            {
                nint popup = FindThreadWindow("#32768");
                Assert.NotEqual(0, popup);
                nint menu = SendMessage(popup, 0x01E1, 0, 0);
                for (uint index = 0; index < 2; index++)
                {
                    Assert.True(GetMenuItemRect(owner, menu, index, out var item));
                    var message = new MenuMessage
                    {
                        Window = owner, Message = 0x0202,
                        Point = new MenuPoint { X = (item.Left + item.Right) / 2, Y = (item.Top + item.Bottom) / 2 }
                    };
                    Assert.False(CallMsgFilter(ref message, 2));
                }
                var escape = new MenuMessage { Window = owner, Message = 0x0100, WParam = 0x1B };
                Assert.False(CallMsgFilter(ref escape, 2));
                Assert.NotEqual(0, FindThreadWindow("#32768"));
            }
            finally { EndMenu(); }
        });
    });

    [NativeFact]
    public void NativeMenuRowsHaveDpiScaledMinimumHeight() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        tray.SetMenu([new TrayMenuItem("Open"), new TrayMenuItem("Quit")]);
        var owner = FindTrayWindow();
        DuringOpenMenu(() =>
        {
            try
            {
                var popup = FindThreadWindow("#32768");
                Assert.NotEqual((nint)0, popup);
                var menu = SendMessage(popup, 0x01E1, 0, 0); // MN_GETHMENU
                Assert.NotEqual((nint)0, menu);
                int minimumHeight = (int)(32 * GetDpiForWindow(owner) / 96);
                for (uint index = 0; index < 2; index++)
                {
                    Assert.True(GetMenuItemRect(owner, menu, index, out var bounds));
                    Assert.True(bounds.Bottom - bounds.Top >= minimumHeight,
                        $"Row {index} is {bounds.Bottom - bounds.Top}px; expected at least {minimumHeight}px.");
                }
            }
            finally { EndMenu(); }
        });
    });

    [NativeFact]
    public void ApplicationLoopKeepsTrayAliveAfterWindowCloses() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        using var view = new BrowserView();
        bool clicked = false;
        var quit = new TrayMenuItem("Quit application");
        quit.Click += (_, _) => { clicked = true; tray.Dispose(); };
        tray.SetMenu([quit]);
        view.Closed += (_, _) => SendMessage(FindTrayWindow(), 0x0111, 1, 0);
        view.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        BrowserApplication.Run(timeout.Token);
        Assert.True(clicked);
    });

    [NativeFact]
    public void CommandsAreQueuedAndNestedDisabledAndStaleItemsAreHandled() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        int clicks = 0;
        var first = new TrayMenuItem("First");
        first.Click += (_, _) => clicks++;
        var child = new TrayMenuItem("Nested");
        child.Click += (_, _) => clicks += 10;
        tray.SetMenu([first, new TrayMenuItem("Parent") { Items = [child] },
            new TrayMenuItem("Disabled") { IsEnabled = false }]);
        var window = FindTrayWindow();
        SendMessage(window, 0x0111, 1, 0);
        SendMessage(window, 0x0111, 3, 0);
        SendMessage(window, 0x0111, 4, 0);
        Assert.Equal(0, clicks);
        tray.ProcessEvents();
        Assert.Equal(11, clicks);
        Assert.Throws<ArgumentException>(() => tray.SetMenu([new TrayMenuItem("")]));
        SendMessage(window, 0x0111, 1, 0);
        tray.ProcessEvents();
        Assert.Equal(12, clicks);
        SendMessage(window, 0x0111, 1, 0);
        tray.SetMenu([new TrayMenuItem("Replacement")]);
        tray.ProcessEvents();
        Assert.Equal(12, clicks);
        tray.SetToolTip("Updated \u4e2d\u6587");
        tray.SetIcon(null);
        tray.SetMenu([]);
    });

    [NativeFact]
    public void HandlerExceptionsAreManagedAndDisposalFromHandlerIsSafe() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        var throwing = new TrayMenuItem("Throw");
        throwing.Click += (_, _) => throw new InvalidOperationException("tray-handler-fault");
        tray.SetMenu([throwing]);
        var window = FindTrayWindow();
        SendMessage(window, 0x0111, 1, 0);
        var exception = Assert.Throws<InvalidOperationException>(tray.ProcessEvents);
        Assert.Equal("tray-handler-fault", exception.Message);
        var quit = new TrayMenuItem("Quit");
        quit.Click += (_, _) => tray.Dispose();
        tray.SetMenu([quit]);
        SendMessage(window, 0x0111, 2, 0);
        tray.ProcessEvents();
        tray.Dispose();
        Assert.Throws<ObjectDisposedException>(() => tray.SetMenu([]));
    });

    [NativeFact]
    public void BrowserLoopDispatchesTrayCommands() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        using var view = new BrowserView();
        bool clicked = false;
        var quit = new TrayMenuItem("Close browser");
        quit.Click += (_, _) => { clicked = true; view.Close(); };
        tray.SetMenu([quit]);
        SendMessage(FindTrayWindow(), 0x0111, 1, 0);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        view.Run(timeout.Token);
        Assert.True(clicked);
    });

    [NativeFact]
    public void TrayOnlyLoopDispatchesAndExitsWhenDisposed() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        bool clicked = false;
        var quit = new TrayMenuItem("Quit");
        quit.Click += (_, _) => { clicked = true; tray.Dispose(); };
        tray.SetMenu([quit]);
        SendMessage(FindTrayWindow(), 0x0111, 1, 0);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        tray.Run(timeout.Token);
        Assert.True(clicked);
    });

    [NativeFact]
    public void OpenNativeMenuCanBeReplacedAndDisposedByAHostTimer() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        tray.SetMenu([new TrayMenuItem("Original menu")]);
        DuringOpenMenu(() => tray.SetMenu([new TrayMenuItem("Replacement")]));
        DuringOpenMenu(tray.Dispose);
        Assert.Throws<ObjectDisposedException>(tray.ProcessEvents);
    });

    [NativeFact]
    public void CrossThreadAccessAndInvalidNativeImagesAreRejected() => NativeLifecycleTests.RunSta(() =>
    {
        using var tray = new TrayIcon();
        Task.Run(() =>
        {
            Assert.Throws<InvalidOperationException>(() => tray.SetMenu([]));
            Assert.Throws<InvalidOperationException>(tray.ProcessEvents);
            Assert.Throws<InvalidOperationException>(tray.Dispose);
            EventHandler handler = (_, _) => { };
            Assert.Throws<InvalidOperationException>(() => tray.DoubleClick += handler);
            Assert.Throws<InvalidOperationException>(() => tray.DoubleClick -= handler);
        }).GetAwaiter().GetResult();
        string path = Path.GetTempFileName();
        try { Assert.Throws<InvalidOperationException>(() => tray.SetIcon(path)); }
        finally { File.Delete(path); }
        tray.SetToolTip("Still usable after rejected update");
    });

    private static void DuringOpenMenu(Action action, nint notification = 0x007B)
    {
        var window = FindTrayWindow();
        bool invoked = false;
        Exception? failure = null;
        TimerProc timer = (hwnd, _, id, _) =>
        {
            KillTimer(hwnd, id);
            invoked = true;
            nint previous = SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(hwnd));
            try
            {
                Assert.NotEqual(0, previous);
                action();
            }
            catch (Exception exception) { failure = exception; EndMenu(); }
            finally
            {
                if (previous != 0 && SetThreadDpiAwarenessContext(previous) == 0)
                    failure ??= new InvalidOperationException("Cannot restore timer DPI context.");
            }
        };
        nuint timerId = SetTimer(window, 1, 100, timer);
        Assert.NotEqual((nuint)0, timerId);
        try { SendMessage(window, 0x8000 + 71, 0, notification); }
        finally { KillTimer(window, timerId); GC.KeepAlive(timer); }
        Assert.True(invoked, "The native popup did not enter its modal event loop.");
        Assert.Null(failure);
    }

    private static nint FindTrayWindow()
    {
        var window = FindThreadWindow("WPFDevelopersTrayHost");
        return window != 0 ? window : throw new InvalidOperationException("The tray's native event window was not created.");
    }

    private static nint FindThreadWindow(string className)
    {
        nint window = 0;
        uint thread = GetCurrentThreadId();
        while ((window = FindWindowEx(0, window, className, null)) != 0)
            if (GetWindowThreadProcessId(window, out _) == thread)
                return window;
        return 0;
    }

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string className, string? title);
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, uint message, nuint wparam, nint lparam);
    [LibraryImport("user32.dll", EntryPoint = "CallMsgFilterW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CallMsgFilter(ref MenuMessage message, int code);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool HiliteMenuItem(nint window, nint menu, uint item, uint flags);
    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);
    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
    [LibraryImport("user32.dll")]
    private static partial uint GetDoubleClickTime();

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void TimerProc(nint window, uint message, nuint id, uint tick);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nuint SetTimer(nint window, nuint id, uint milliseconds, TimerProc callback);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool KillTimer(nint window, nuint id);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EndMenu();
    [StructLayout(LayoutKind.Sequential)]
    private struct MenuRect { internal int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MenuPoint { internal int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MenuMessage
    {
        internal nint Window;
        internal uint Message;
        internal nuint WParam;
        internal nint LParam;
        internal uint Time;
        internal MenuPoint Point;
        internal uint Private;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MenuItemInfo
    {
        internal uint Size, Mask, Type, State, Id;
        internal nint Submenu, CheckedBitmap, UncheckedBitmap;
        internal nuint Data;
        internal nint Text;
        internal uint TextLength;
        internal nint Bitmap;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct DrawItem
    {
        internal uint Type, ControlId, ItemId, Action, State;
        internal nint Window, DC;
        internal MenuRect Bounds;
        internal nuint Data;
    }
    [LibraryImport("user32.dll", EntryPoint = "GetMenuItemInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMenuItemInfo(nint menu, uint item,
        [MarshalAs(UnmanagedType.Bool)] bool byPosition, ref MenuItemInfo info);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ScreenToClient(nint window, ref MenuPoint point);
    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMenuItemRect(nint window, nint menu, uint item, out MenuRect bounds);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out MenuRect bounds);
    [LibraryImport("user32.dll")]
    private static partial int GetWindowRgn(nint window, nint region);
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateRectRgn(int left, int top, int right, int bottom);
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PtInRegion(nint region, int x, int y);
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint handle);
    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);
    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);
    [LibraryImport("gdi32.dll")]
    private static partial uint GetPixel(nint dc, int x, int y);
}
