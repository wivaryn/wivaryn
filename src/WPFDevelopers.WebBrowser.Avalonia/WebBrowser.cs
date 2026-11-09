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
            validate: value => value is null || Uri.TryCreate(value, UriKind.Absolute, out _),
            coerce: (owner, value) =>
            {
                if (((WebBrowser)owner)._application is not null && value is not null)
                    throw new InvalidOperationException("Source cannot be set while local application content is configured.");
                return value;
            });

    private BrowserView? _view;
    private DispatcherTimer? _timer;
    private string? _html;
    private LocalApplication? _application;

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
    public event EventHandler<string>? PolicyDenied;
    public event EventHandler<string>? ProcessFailed;
    public event EventHandler<Exception>? ApplicationCommandFailed;

    /// <summary>Configure before attachment. A local application cannot be replaced with URL/HTML content.</summary>
    public void LoadApplication(LocalApplication application)
    {
        Dispatcher.UIThread.VerifyAccess();
        ArgumentNullException.ThrowIfNull(application);
        if (_view is not null || _application is not null)
            throw new InvalidOperationException("Set the local application once, before attachment.");
        if (Source is not null || _html is not null)
            throw new InvalidOperationException("Local application content cannot be combined with Source or HTML.");
        _application = application;
    }

    public void ReloadApplication() => GetView().ReloadApplication();

    public void NavigateToHtml(string html)
    {
        Dispatcher.UIThread.VerifyAccess();
        if (_application is not null)
            throw new InvalidOperationException("Local application content cannot be replaced with HTML.");
        ArgumentNullException.ThrowIfNull(html);
        _html = html;
        _view?.NavigateToHtml(html);
    }

    public void ExecuteJavaScript(string script) => GetView().ExecuteJavaScript(script);
    public void SendMessage(string message) => GetView().SendMessage(message);
    public Task SendMessageAsync(string message, CancellationToken cancellationToken = default) =>
        GetView().SendMessageAsync(message, cancellationToken);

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
            view.PolicyDenied += (_, policy) => PolicyDenied?.Invoke(this, policy);
            view.ProcessFailed += (_, error) =>
            {
                if (ProcessFailed is { } handler)
                    handler(this, error);
                else if (Error is { } errorHandler)
                    errorHandler(this, error);
                else
                    throw new InvalidOperationException(error);
            };
            view.ApplicationCommandFailed += (_, error) =>
            {
                if (ApplicationCommandFailed is { } handler)
                    handler(this, error);
                else if (Error is { } errorHandler)
                    errorHandler(this, error.ToString());
                else
                    throw new InvalidOperationException("An application command failed.", error);
            };
            if (_application is not null) view.LoadApplication(_application);
            else if (_html is not null) view.NavigateToHtml(_html);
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
            if (_application is not null)
                return;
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
