using Avalonia.Threading;

namespace WPFDevelopers.WebBrowser.Avalonia;

/// <summary>Dispatches a Core tray's events using Avalonia's UI loop, even when no WebView is attached.</summary>
public sealed class AvaloniaTrayIcon : IDisposable
{
    private readonly DispatcherTimer _timer;
    private bool _disposed;

    public TrayIcon Icon { get; }

    public AvaloniaTrayIcon(TrayOptions? options = null)
    {
        Dispatcher.UIThread.VerifyAccess();
        Icon = new TrayIcon(options);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private void OnTick(object? sender, EventArgs e) => Icon.ProcessEvents();

    public void Dispose()
    {
        Dispatcher.UIThread.VerifyAccess();
        if (_disposed)
            return;
        _timer.Stop();
        _timer.Tick -= OnTick;
        Icon.Dispose();
        _disposed = true;
    }
}
