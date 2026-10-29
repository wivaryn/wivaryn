using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace WPFDevelopers.WebBrowser.Avalonia;

/// <summary>Optional native WebView host. Linux requires Avalonia's X11 backend.</summary>
public sealed class WebBrowser : NativeControlHost
{
    public static readonly StyledProperty<string?> SourceProperty =
        AvaloniaProperty.Register<WebBrowser, string?>(nameof(Source),
            validate: value => value is null || Uri.TryCreate(value, UriKind.Absolute, out _));

    private BrowserView? _view;
    private DispatcherTimer? _timer;
    private string? _html;

    /// <summary>Set before the native control is created.</summary>
    public BrowserOptions Options { get; set; } = new();

    public string? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public event EventHandler<string>? NavigationCompleted;
    public event EventHandler<string>? MessageReceived;
    public event EventHandler<string>? Error;

    public void NavigateToHtml(string html)
    {
        Dispatcher.UIThread.VerifyAccess();
        ArgumentNullException.ThrowIfNull(html);
        _html = html;
        _view?.NavigateToHtml(html);
    }

    public void ExecuteJavaScript(string script) => GetView().ExecuteJavaScript(script);
    public void SendMessage(string message) => GetView().SendMessage(message);

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var descriptor = OperatingSystem.IsWindows() ? "HWND" :
            OperatingSystem.IsMacOS() ? "NSView" : "XID";
        if (parent.HandleDescriptor != descriptor)
            throw new PlatformNotSupportedException(
                $"Expected a {descriptor} parent, got {parent.HandleDescriptor}. Linux embedding requires X11.");

        var view = BrowserView.CreateEmbedded(parent.Handle, Options);
        try
        {
            if (view.NativeHandle == 0)
                throw new InvalidOperationException("The native WebView did not expose a compatible child handle.");
            view.NavigationCompleted += (_, url) => NavigationCompleted?.Invoke(this, url);
            view.MessageReceived += (_, message) => MessageReceived?.Invoke(this, message);
            view.Error += (_, error) =>
            {
                if (Error is { } handler)
                    handler(this, error);
                else
                    throw new InvalidOperationException(error);
            };
            if (_html is not null) view.NavigateToHtml(_html);
            else view.Navigate(Source ?? "about:blank");
            _view = view;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += OnTick;
            _timer.Start();
            return new PlatformHandle(view.NativeHandle, descriptor);
        }
        catch
        {
            _timer?.Stop();
            _timer = null;
            _view = null;
            view.Dispose();
            throw;
        }
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= OnTick;
            _timer = null;
        }
        _view?.Dispose();
        _view = null;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty)
        {
            _html = null;
            _view?.Navigate(Source ?? "about:blank");
        }
    }

    private void OnTick(object? sender, EventArgs e) => _view?.ProcessEvents();

    private BrowserView GetView()
    {
        Dispatcher.UIThread.VerifyAccess();
        return _view ?? throw new InvalidOperationException("The WebView is not attached to a native host.");
    }
}
