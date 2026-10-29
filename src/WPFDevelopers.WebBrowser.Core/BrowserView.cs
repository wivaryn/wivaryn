using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace WPFDevelopers.WebBrowser;

/// <summary>A thread-affine system WebView, either standalone or embedded in a native parent.</summary>
public sealed unsafe class BrowserView : IDisposable
{
    private sealed class CallbackState
    {
        internal readonly ConcurrentQueue<(int Kind, string Text)> Events = new();
        internal Exception? Fault;
    }

    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly bool _embedded;
    private readonly CallbackState _callbacks = new();
    private GCHandle _context;
    private nint _native;
    private bool _processing;

    public event EventHandler<string>? NavigationCompleted;
    public event EventHandler<string>? MessageReceived;
    public event EventHandler<string>? Error;
    public event EventHandler? Closed;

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
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("Only Windows, macOS and Linux are supported.");
        if (OperatingSystem.IsWindows() && Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("Create the WebView on an STA thread. Use [STAThread] on Main.");

        _embedded = embedded;
        if (NativeMethods.AbiVersion() != 2)
            throw new InvalidOperationException("Incompatible native bridge. Rebuild the native library.");
        _context = GCHandle.Alloc(_callbacks);
        try
        {
            _native = NativeMethods.Create(parent, options.Title, options.Width, options.Height,
                options.EnableDeveloperTools ? 1 : 0, options.UserDataDirectory,
                &OnNativeEvent, GCHandle.ToIntPtr(_context));
            if (_native == 0)
                throw NativeMethods.Error();
        }
        finally
        {
            if (_native == 0)
                _context.Free();
        }
    }

    public nint NativeHandle
    {
        get { VerifyAccess(); return NativeMethods.Handle(_native); }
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
    }

    public void NavigateToHtml(string html)
    {
        VerifyAccess();
        ArgumentNullException.ThrowIfNull(html);
        if (html.Contains('\0'))
            throw new ArgumentException("HTML cannot contain embedded null characters.", nameof(html));
        Check(NativeMethods.Navigate(_native, html, 1));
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

    /// <summary>Runs a standalone window on the creating thread until it closes.</summary>
    public void Run(CancellationToken cancellationToken = default)
    {
        VerifyAccess();
        if (_embedded)
            throw new InvalidOperationException("An embedded WebView uses its host's event loop.");
        while (_native != 0 && NativeMethods.IsOpen(_native) != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Check(NativeMethods.Poll(_native, 1));
            ProcessEvents();
        }
        if (_native != 0)
            ProcessEvents();
    }

    /// <summary>Drains notifications on the creating thread. Embedded hosts call this regularly.</summary>
    public void ProcessEvents()
    {
        VerifyAccess();
        if (_processing)
            return;
        _processing = true;
        try
        {
            if (_embedded && OperatingSystem.IsLinux())
                Check(NativeMethods.Poll(_native, 0));
            TrayIcon.DispatchPendingEvents();
            if (_callbacks.Fault is { } fault)
            {
                _callbacks.Fault = null;
                ExceptionDispatchInfo.Capture(fault).Throw();
            }
            while (_native != 0 && _callbacks.Events.TryDequeue(out var notification))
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
                        if (Error is { } handler)
                            handler(this, notification.Text);
                        else
                            throw new InvalidOperationException(notification.Text);
                        break;
                    case 4: Closed?.Invoke(this, EventArgs.Empty); break;
                }
            }
        }
        finally { _processing = false; }
    }

    public void Close()
    {
        VerifyAccess();
        NativeMethods.Close(_native);
    }

    public void Dispose()
    {
        if (_native == 0)
            return;
        VerifyAccess();
        NativeMethods.Destroy(_native);
        _native = 0;
        _context.Free();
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
            state.Events.Enqueue((kind, Marshal.PtrToStringUTF8(text) ?? string.Empty));
        }
        catch (Exception exception)
        {
            // Never unwind a managed exception through the native browser engine.
            state.Fault = exception;
        }
    }
}
