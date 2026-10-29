using System.Runtime.InteropServices;
using Xunit;

namespace WPFDevelopers.WebBrowser.Tests;

public sealed partial class NativeTrayTests
{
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
        }).GetAwaiter().GetResult();
        string path = Path.GetTempFileName();
        try { Assert.Throws<InvalidOperationException>(() => tray.SetIcon(path)); }
        finally { File.Delete(path); }
        tray.SetToolTip("Still usable after rejected update");
    });

    private static void DuringOpenMenu(Action action)
    {
        var window = FindTrayWindow();
        bool invoked = false;
        Exception? failure = null;
        TimerProc timer = (hwnd, _, id, _) =>
        {
            KillTimer(hwnd, id);
            invoked = true;
            try { action(); }
            catch (Exception exception) { failure = exception; EndMenu(); }
        };
        nuint timerId = SetTimer(window, 1, 100, timer);
        Assert.NotEqual((nuint)0, timerId);
        try { SendMessage(window, 0x8000 + 71, 0, 0x007B); }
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
    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);
    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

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
}
