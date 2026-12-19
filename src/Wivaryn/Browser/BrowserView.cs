using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Wivaryn;

/// <summary>A thread-affine system WebView, either standalone or embedded in a native parent.</summary>
public sealed unsafe partial class BrowserView : IDisposable
{
    private sealed class CallbackState
    {
        internal readonly ConcurrentQueue<(int Kind, string Text, long Epoch)> Events = new();
        internal readonly UiWorkQueue Work = new();
        internal Exception? Fault;
        internal long Epoch;
        internal bool Closed;
    }

    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly bool _embedded;
    private readonly CallbackState _callbacks = new();
    private GCHandle _context;
    private nint _native;
    private bool _processing;
    private bool _navigationRequested;
    private ApplicationProtocol? _application;
    public Uri? ApplicationUri { get; private set; }
    internal bool IsEmbedded => _embedded;

    public event EventHandler<string>? NavigationCompleted;
    public event EventHandler<string>? MessageReceived;
    public event EventHandler<string>? Error;
    public event EventHandler? Closed;
    public event EventHandler<string>? PolicyDenied;
    public event EventHandler<string>? ProcessFailed;
    public event EventHandler<Exception>? ApplicationCommandFailed;

    public bool SupportsLocalApplications
    {
        get { VerifyAccess(); return (NativeMethods.Features() & 1) != 0; }
    }

    public BrowserView(BrowserOptions? options = null) : this(0, options, false) { }

    public static BrowserView CreateEmbedded(nint parent, BrowserOptions? options = null)
    {
        if (parent == 0)
            throw new ArgumentException("A native parent handle is required.", nameof(parent));
        return new BrowserView(parent, options, true);
    }

    private BrowserView(nint parent, BrowserOptions? options, bool embedded)
    {
        options ??= new BrowserOptions();
        options.Validate();
        bool enableDeveloperTools = IsDeveloperToolsEnabled(options.EnableDeveloperTools);
        if (options.UseCustomTitleBar && embedded)
            throw new ArgumentException("A custom title bar requires a standalone window.", nameof(options));
        if (options.UseCustomTitleBar && !OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Custom title bars currently require Windows.");
        if (options.LinuxApplicationId is not null && (embedded || !OperatingSystem.IsLinux()))
            throw new PlatformNotSupportedException("A Linux application ID requires a standalone Linux window.");
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("Only Windows, macOS and Linux are supported.");
        if (OperatingSystem.IsWindows() && Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("Create the WebView on an STA thread. Use [STAThread] on Main.");

        _embedded = embedded;
        try
        {
            NativeMethods.EnsureInitialized();
            if (NativeMethods.AbiVersion() != 5)
                throw new InvalidOperationException("Incompatible native bridge ABI. Rebuild the native library.");
            if (enableDeveloperTools && OperatingSystem.IsMacOS())
                NativeMethods.PrepareMacDeveloperTools();
        }
        catch (Exception exception) when (exception is DllNotFoundException
            or EntryPointNotFoundException or BadImageFormatException or InvalidOperationException)
        {
            NativeMessageBox.ShowStartupFailure(exception.Message);
            throw;
        }
        bool centerOnCursorScreen = OperatingSystem.IsWindows() && !embedded;
        if (centerOnCursorScreen && (NativeMethods.Features() & 4) == 0)
            throw new PlatformNotSupportedException("Startup centering requires an updated native bridge. Rebuild the native library.");
        if (options.LinuxApplicationId is not null && (NativeMethods.Features() & 32) == 0)
            throw new PlatformNotSupportedException("Linux desktop integration requires an updated native bridge. Rebuild the native library.");
        _context = GCHandle.Alloc(_callbacks);
        try
        {
            _native = options.LinuxApplicationId is not null
                ? NativeMethods.CreateLinuxDesktop(options.LinuxApplicationId, options.Title, options.Width, options.Height,
                    enableDeveloperTools ? 1 : 0, options.EnableDefaultContextMenu ? 1 : 0,
                    options.UserDataDirectory, &OnNativeEvent, GCHandle.ToIntPtr(_context))
                : centerOnCursorScreen
                ? NativeMethods.CreateCentered(parent, options.Title, options.Width, options.Height,
                    enableDeveloperTools ? 1 : 0, options.EnableDefaultContextMenu ? 1 : 0,
                    options.UserDataDirectory, &OnNativeEvent, GCHandle.ToIntPtr(_context))
                : NativeMethods.Create(parent, options.Title, options.Width, options.Height,
                    enableDeveloperTools ? 1 : 0, options.EnableDefaultContextMenu ? 1 : 0,
                    options.UserDataDirectory, &OnNativeEvent, GCHandle.ToIntPtr(_context));
            if (_native == 0)
                throw NativeMethods.Error();
            Check(NativeMethods.SetOpenExternalLinks(_native, options.OpenExternalLinksInBrowser ? 1 : 0));
            if (options.UseCustomTitleBar)
            {
                VerifyWindowSupport();
                Check(NativeMethods.WindowSetChrome(_native, 1));
            }
            string? iconPath = OperatingSystem.IsWindows()
                ? options.WindowsIconPath ?? options.IconPath
                : OperatingSystem.IsLinux()
                    ? options.LinuxIconPath ?? options.IconPath
                    : options.MacIconPath ?? options.IconPath;
            if (iconPath is not null)
            {
                if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
                {
                    if (_embedded)
                        throw new ArgumentException("An embedded WebView cannot set a standalone window icon.", nameof(options));
                    SetWindowIcon(iconPath);
                }
                else if (OperatingSystem.IsMacOS())
                {
                    BrowserApplication.SetMacDockIcon(iconPath);
                }
            }
        }
        catch (Exception exception)
        {
            if (_native == 0)
                NativeMessageBox.ShowStartupFailure(exception.Message);
            if (_native != 0)
            {
                NativeMethods.Destroy(_native);
                _native = 0;
            }
            throw;
        }
        finally
        {
            if (_native == 0)
                _context.Free();
        }
        BrowserRuntime.Current.Register(this);
    }

    internal static bool IsDeveloperToolsEnabled(bool optionEnabled) =>
        optionEnabled || AppContext.TryGetSwitch("Wivaryn.EnableDeveloperTools", out bool buildEnabled) && buildEnabled;

    public nint NativeHandle
    {
        get { VerifyAccess(); return NativeMethods.Handle(_native); }
    }

    internal void ShowMessageBox(string message, string title, NativeMessageBoxIcon icon)
    {
        VerifyAccess();
        if (_embedded)
            throw new InvalidOperationException("An owned message box requires a standalone browser window.");
        if (NativeMethods.IsOpen(_native) == 0)
            throw new InvalidOperationException("The browser is closed.");
        if ((NativeMethods.Features() & 64) == 0)
            throw new PlatformNotSupportedException(
                "Owned message boxes require an updated native bridge. Rebuild or update the native bridge and ensure the application loads the new version.");
        Check(NativeMethods.ShowOwnedMessageBox(_native, message, title, (int)icon));
    }

    public bool IsOpen
    {
        get { VerifyAccess(); return NativeMethods.IsOpen(_native) != 0; }
    }

    public void Navigate(string url)
    {
        VerifyAccess();
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        if (url.Contains('\0'))
            throw new ArgumentException("URLs cannot contain embedded null characters.", nameof(url));
        if (!Uri.TryCreate(url, UriKind.Absolute, out _))
            throw new ArgumentException("An absolute URL is required.", nameof(url));
        Check(NativeMethods.Navigate(_native, url, 0));
        _navigationRequested = true;
    }

    public void NavigateToHtml(string html)
    {
        VerifyAccess();
        ArgumentNullException.ThrowIfNull(html);
        if (html.Contains('\0'))
            throw new ArgumentException("HTML cannot contain embedded null characters.", nameof(html));
        Check(NativeMethods.Navigate(_native, html, 1));
        _navigationRequested = true;
    }

    /// <summary>Loads an isolated resource catalog. Call once, immediately after construction, before pumping events.</summary>
    public void LoadApplication(LocalApplication application)
    {
        VerifyAccess();
        ArgumentNullException.ThrowIfNull(application);
        if (_navigationRequested || _application is not null)
            throw new InvalidOperationException("Load the application once, before any navigation.");
        if (!SupportsLocalApplications)
            throw new PlatformNotSupportedException("Local application resources and authorized commands currently require Windows.");
        string origin = $"https://wd-{Guid.NewGuid():N}.localhost/";
        Check(NativeMethods.AppConfigure(_native, origin, ApplicationScript.Source));
        foreach (var asset in application.Assets)
        {
            fixed (byte* bytes = asset.Bytes)
                Check(NativeMethods.AppResource(_native, asset.Path, asset.ContentType, bytes, asset.Bytes.Length));
        }
        _application = new(application);
        ApplicationUri = new Uri(origin + application.EntryPath[1..]);
        Navigate(ApplicationUri.AbsoluteUri);
    }

    /// <summary>Reloads the registered entry document; does not automatically retry crashed processes.</summary>
    public void ReloadApplication()
    {
        VerifyAccess();
        if (ApplicationUri is null)
            throw new InvalidOperationException("No local application has been loaded.");
        Navigate(ApplicationUri.AbsoluteUri);
    }

    /// <summary>Schedules script execution. Call after NavigationCompleted; failures raise Error.</summary>
    public void ExecuteJavaScript(string script)
    {
        VerifyAccess();
        ArgumentException.ThrowIfNullOrWhiteSpace(script);
        if (script.Contains('\0'))
            throw new ArgumentException("Scripts cannot contain embedded null characters.", nameof(script));
        Check(NativeMethods.Execute(_native, script));
    }

    /// <summary>Delivers a string through the page's window "message" event.</summary>
    public void SendMessage(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        ExecuteJavaScript("window.dispatchEvent(new MessageEvent('message',{data:"
            + JsonSerializer.Serialize(message, BridgeJsonContext.Default.String) + "}));");
    }

    /// <summary>Queues a message from any thread. Dispatch failures propagate from the owning UI loop.</summary>
    public void PostMessage(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        _callbacks.Work.Post(() => SendMessage(message));
    }

    /// <summary>Queues work on the owning UI thread. Cancellation only cancels work that has not started.</summary>
    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        return _callbacks.Work.Enqueue(action, cancellationToken);
    }

    /// <summary>Completes when the UI thread submits the message, not when JavaScript receives it.</summary>
    public Task SendMessageAsync(string message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        return InvokeAsync(() => SendMessage(message), cancellationToken);
    }

    /// <summary>Runs a standalone window on the creating thread until it closes.</summary>
    public void Run(CancellationToken cancellationToken = default)
    {
        VerifyAccess();
        if (_embedded)
            throw new InvalidOperationException("An embedded WebView uses its host's event loop.");
        BrowserRuntime.Current.Run(() => _native != 0 && NativeMethods.IsOpen(_native) != 0,
            cancellationToken);
    }

    /// <summary>Drains notifications on the creating thread. Embedded hosts call this regularly.</summary>
    public void ProcessEvents()
    {
        VerifyAccess();
        BrowserRuntime.Current.ProcessEvents();
    }

    internal void DispatchEvents()
    {
        if (_processing)
            return;
        _processing = true;
        try
        {
            if (_callbacks.Closed)
                _application?.Dispose();
            _application?.Synchronize(_callbacks.Epoch);
            if (_callbacks.Fault is { } fault)
            {
                _callbacks.Fault = null;
                ExceptionDispatchInfo.Capture(fault).Throw();
            }
            for (int i = 0; i < UiWorkQueue.DispatchBudget && _native != 0
                && _callbacks.Events.TryDequeue(out var notification); i++)
            {
                switch (notification.Kind)
                {
                    case 1: NavigationCompleted?.Invoke(this, notification.Text); break;
                    case 2:
                        var message = JsonSerializer.Deserialize(notification.Text, BridgeJsonContext.Default.String)
                            ?? throw new InvalidOperationException("The JavaScript bridge returned a null message.");
                        MessageReceived?.Invoke(this, message);
                        break;
                    case 3:
                    case 11:
                        if (notification.Kind == 11)
                            NativeMessageBox.ShowStartupFailure(notification.Text);
                        if (Error is { } handler)
                            handler(this, notification.Text);
                        else
                            throw new InvalidOperationException(notification.Text);
                        break;
                    case 4:
                        _application?.Dispose();
                        Closed?.Invoke(this, EventArgs.Empty);
                        break;
                    case 5: _application?.Receive(notification.Epoch, notification.Text); break;
                    case 6: _application?.Synchronize(_callbacks.Epoch); break;
                    case 7: PolicyDenied?.Invoke(this, notification.Text); break;
                    case 8:
                        if (ProcessFailed is { } processFailed)
                            processFailed(this, notification.Text);
                        else if (Error is { } processError)
                            processError(this, notification.Text);
                        else
                            throw new InvalidOperationException(notification.Text);
                        break;
                    case 9:
                        if (_native != 0 && NativeMethods.IsOpen(_native) != 0)
                        {
                            var closing = new System.ComponentModel.CancelEventArgs();
                            _closing?.Invoke(this, closing);
                            if (!closing.Cancel && _native != 0 && NativeMethods.IsOpen(_native) != 0)
                                Close();
                        }
                        break;
                    case 10:
                        if (_native != 0 && NativeMethods.IsOpen(_native) != 0)
                            WindowStateChanged?.Invoke(this, EventArgs.Empty);
                        break;
                }
            }
            if (_native != 0 && !_callbacks.Closed)
                _application?.Drain(_callbacks.Epoch,
                    json => Check(NativeMethods.AppReply(_native, (ulong)_callbacks.Epoch, json)),
                    exception =>
                    {
                        if (ApplicationCommandFailed is { } failed)
                            failed(this, exception);
                        else if (Error is { } error)
                            error(this, exception.ToString());
                        else
                            throw new InvalidOperationException("An application command failed.", exception);
                    });
            _callbacks.Work.Drain();
        }
        finally { _processing = false; }
    }

    public void Close()
    {
        VerifyAccess();
        try { _application?.Dispose(); }
        finally
        {
            _callbacks.Work.Stop(new InvalidOperationException("The browser is closed."));
            NativeMethods.Close(_native);
        }
    }

    public void Dispose()
    {
        if (_native == 0)
            return;
        VerifyAccess();
        try { _application?.Dispose(); }
        finally
        {
            _callbacks.Work.Stop(new ObjectDisposedException(nameof(BrowserView)));
            NativeMethods.Destroy(_native);
            _native = 0;
            BrowserRuntime.Current.Unregister(this);
            _context.Free();
        }
    }

    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("WebView operations must run on the creating UI thread.");
        ObjectDisposedException.ThrowIf(_native == 0, this);
    }

    private static void Check(int result)
    {
        if (result == 0)
            throw NativeMethods.Error();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeEvent(nint context, int kind, nint text)
    {
        var state = (CallbackState)GCHandle.FromIntPtr(context).Target!;
        try
        {
            if (kind == 4)
            {
                state.Closed = true;
                state.Work.Stop(new InvalidOperationException("The browser is closed."));
            }
            if (kind == 6)
                state.Epoch++;
            state.Events.Enqueue((kind, Marshal.PtrToStringUTF8(text) ?? string.Empty, state.Epoch));
        }
        catch (Exception exception)
        {
            // Never unwind a managed exception through the native browser engine.
            state.Fault = exception;
        }
    }
}
