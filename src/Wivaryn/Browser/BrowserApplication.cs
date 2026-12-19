namespace Wivaryn;

/// <summary>Coordinates browser and tray events on the calling UI thread.</summary>
public static class BrowserApplication
{
    /// <summary>Sets the process-wide macOS Dock icon from an image file on the main thread.
    /// The Finder icon must be configured separately in the application bundle.</summary>
    public static void SetMacDockIcon(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.Contains('\0'))
            throw new ArgumentException("The icon path cannot contain null characters.", nameof(path));
        if (!OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException("The Dock icon is only available on macOS.");
        string fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("The Dock icon file does not exist.", fullPath);
        NativeMethods.EnsureInitialized();
        if ((NativeMethods.Features() & 128) == 0)
            throw new PlatformNotSupportedException("The macOS Dock icon requires an updated native bridge.");
        if (NativeMethods.SetMacDockIcon(fullPath) == 0)
            throw NativeMethods.Error();
    }

    /// <summary>Runs until all standalone windows close and all trays are disposed, or Exit is called.</summary>
    public static void Run(CancellationToken cancellationToken = default) =>
        BrowserRuntime.Current.Run(null, cancellationToken);

    /// <summary>Requests exit from the current thread's active standalone loop without disposing its objects.</summary>
    public static void Exit() => BrowserRuntime.Current.Exit();

    /// <summary>Dispatches this thread's registered objects. Native hosts must keep pumping their own UI loop.</summary>
    public static void ProcessEvents() => BrowserRuntime.Current.ProcessEvents();
}

internal sealed class BrowserRuntime
{
    [ThreadStatic]
    private static BrowserRuntime? _current;
    internal static BrowserRuntime Current => _current ??= new();

    private readonly HashSet<BrowserView> _browsers = [];
    private readonly HashSet<TrayIcon> _trays = [];
    private bool _running;
    private bool _processing;
    private bool _exitRequested;

    internal void Register(BrowserView view) => _browsers.Add(view);
    internal void Unregister(BrowserView view) => _browsers.Remove(view);
    internal void Register(TrayIcon tray) => _trays.Add(tray);
    internal void Unregister(TrayIcon tray) => _trays.Remove(tray);

    internal void Exit()
    {
        if (!_running)
            throw new InvalidOperationException("There is no active browser application loop on this thread.");
        _exitRequested = true;
    }

    internal void Run(Func<bool>? keepRunning, CancellationToken cancellationToken)
    {
        if (_running || _processing)
            throw new InvalidOperationException("A browser application loop cannot be nested.");
        if (_browsers.Any(view => view.IsEmbedded))
            throw new InvalidOperationException("Embedded WebViews use their host's event loop.");
        _running = true;
        _exitRequested = false;
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DispatchEvents();
                if (_exitRequested || !(keepRunning?.Invoke() ?? HasStandaloneObjects()))
                    break;
                Check(NativeMethods.Poll(0, 1));
            }
        }
        finally { _running = false; }
    }

    private bool HasStandaloneObjects() =>
        _trays.Count != 0 || _browsers.Any(view => view.IsOpen);

    internal void ProcessEvents()
    {
        if (_processing)
            return;
        if (OperatingSystem.IsLinux() && (_browsers.Count != 0 || _trays.Count != 0))
            Check(NativeMethods.Poll(0, 0));
        DispatchEvents();
    }

    private void DispatchEvents()
    {
        if (_processing)
            return;
        _processing = true;
        try
        {
            foreach (var tray in _trays.ToArray())
                if (_trays.Contains(tray))
                    tray.DispatchEvents();
            foreach (var browser in _browsers.ToArray())
                if (_browsers.Contains(browser))
                    browser.DispatchEvents();
        }
        finally { _processing = false; }
    }

    private static void Check(int result)
    {
        if (result == 0)
            throw NativeMethods.Error();
    }
}
