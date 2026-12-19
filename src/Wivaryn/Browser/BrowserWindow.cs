using System.ComponentModel;

namespace Wivaryn;

public enum BrowserWindowState
{
    Normal,
    Minimized,
    Maximized
}

public enum BrowserResizeEdge
{
    Left = 10,
    Right = 11,
    Top = 12,
    TopLeft = 13,
    TopRight = 14,
    Bottom = 15,
    BottomLeft = 16,
    BottomRight = 17
}

public sealed unsafe partial class BrowserView
{
    private EventHandler<CancelEventArgs>? _closing;

    /// <summary>Whether this is a standalone Windows window with the native window API available.</summary>
    public bool SupportsWindowManagement
    {
        get
        {
            VerifyAccess();
            return !_embedded && OperatingSystem.IsWindows() && (NativeMethods.Features() & 2) != 0;
        }
    }

    /// <summary>Whether this standalone window supports showing, hiding, activation and close notifications on the current platform.</summary>
    public bool SupportsWindowVisibility
    {
        get
        {
            VerifyAccess();
            return SupportsWindowManagement ||
                (!_embedded && ((OperatingSystem.IsLinux() && (NativeMethods.Features() & 16) != 0) ||
                    (OperatingSystem.IsMacOS() && (NativeMethods.Features() & 256) != 0)));
        }
    }

    /// <summary>Raised on the owning UI loop for native close requests. Cancel to hide to tray instead.
    /// Close() and Dispose() always close, without raising this event.</summary>
    public event EventHandler<CancelEventArgs> Closing
    {
        add
        {
            VerifyWindowVisibility();
            if (value is null) return;
            if (_closing is null) Check(NativeMethods.WindowAction(_native, 10, 1));
            _closing += value;
        }
        remove
        {
            VerifyWindowVisibility();
            _closing -= value;
            if (_closing is null && NativeMethods.IsOpen(_native) != 0)
                Check(NativeMethods.WindowAction(_native, 10, 0));
        }
    }

    /// <summary>Raised on the owning UI loop after a native size/state transition. Read WindowState for current state.</summary>
    public event EventHandler? WindowStateChanged;

    public BrowserWindowState WindowState
    {
        get
        {
            VerifyWindowSupport();
            int state = NativeMethods.WindowState(_native);
            return state switch
            {
                0 => BrowserWindowState.Normal,
                1 => BrowserWindowState.Minimized,
                2 => BrowserWindowState.Maximized,
                _ => throw NativeMethods.Error()
            };
        }
    }

    /// <summary>Shows the window, restoring it if minimized and preserving maximized state.</summary>
    public void Show() => PerformVisibilityAction(1);
    public void Hide() => PerformVisibilityAction(2);
    /// <summary>Requests foreground activation; the desktop window manager may restrict focus stealing.</summary>
    public void Activate() => PerformVisibilityAction(3);
    public void Minimize() => PerformWindowAction(4);
    public void Maximize() => PerformWindowAction(5);
    public void Restore() => PerformWindowAction(6);
    /// <summary>Starts the native move loop at the cursor. Call during a left-button drag, not pointer-down.</summary>
    public void BeginDrag() => PerformWindowAction(7);
    /// <summary>Starts the native resize loop at the cursor. Does nothing while maximized.</summary>
    public void BeginResize(BrowserResizeEdge edge)
    {
        if (edge is < BrowserResizeEdge.Left or > BrowserResizeEdge.BottomRight)
            throw new ArgumentOutOfRangeException(nameof(edge));
        PerformWindowAction(8, (int)edge);
    }
    /// <summary>Displays the native system menu at the current cursor position.</summary>
    public void ShowSystemMenu() => PerformWindowAction(9);

    /// <summary>Centers a normal standalone Windows window in the cursor monitor's work area.
    /// Preserves its physical-pixel size, shrinking only to fit within 90% of the work area.
    /// Does not show or activate the window, or change the caller's DPI context.</summary>
    public void CenterOnCursorScreen() => PerformWindowAction(11);

    /// <summary>Loads a window icon: ICO on Windows, a GdkPixbuf-supported image on Linux.
    /// Wayland docks also require an installed .desktop entry matching LinuxApplicationId.</summary>
    public void SetWindowIcon(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.Contains('\0')) throw new ArgumentException("The icon path cannot contain null characters.", nameof(path));
        VerifyWindowVisibility();
        if (OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException("Window icons are only supported on Windows and Linux.");
        if (OperatingSystem.IsLinux() && (NativeMethods.Features() & 32) == 0)
            throw new PlatformNotSupportedException("Linux window icons require an updated native bridge.");
        Check(NativeMethods.WindowSetIcon(_native, Path.GetFullPath(path)));
    }

    /// <summary>Sets the Windows frame, opaque WebView/host background (0xRRGGBB), and profile color scheme.
    /// With followSystem, the browser scheme follows the OS; the caller must update dark/background on OS changes.
    /// Does not reload or restyle page content. The color scheme applies to other WebViews sharing the profile.</summary>
    public void SetWindowTheme(bool dark, uint backgroundRgb, bool followSystem = false)
    {
        if (backgroundRgb > 0xFFFFFF) throw new ArgumentOutOfRangeException(nameof(backgroundRgb));
        VerifyWindowSupport();
        if ((NativeMethods.Features() & 8) == 0)
            throw new PlatformNotSupportedException("Window themes require an updated native bridge.");
        Check(NativeMethods.WindowSetTheme(_native, dark ? 1 : 0, backgroundRgb, followSystem ? 1 : 0));
    }

    private void PerformWindowAction(int action, int argument = 0)
    {
        VerifyWindowSupport();
        Check(NativeMethods.WindowAction(_native, action, argument));
    }

    private void PerformVisibilityAction(int action)
    {
        VerifyWindowVisibility();
        Check(NativeMethods.WindowAction(_native, action, 0));
    }

    private void VerifyWindowVisibility()
    {
        VerifyAccess();
        if (!SupportsWindowVisibility)
            throw new PlatformNotSupportedException(
                "Window visibility requires a supported standalone window and an updated native bridge.");
    }

    private void VerifyWindowSupport()
    {
        VerifyAccess();
        if (!SupportsWindowManagement)
            throw new PlatformNotSupportedException(
                "Window management requires a standalone Windows window and an updated native bridge.");
    }
}
