using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace Wivaryn;

/// <summary>A native tray icon with user-defined menus; no browser instance is required.</summary>
public sealed unsafe class TrayIcon : IDisposable
{
    private sealed class CallbackState
    {
        internal readonly ConcurrentQueue<(int Id, string Error)> Events = new();
        internal Exception? Fault;
    }

    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly CallbackState _callbacks = new();
    private GCHandle _context;
    private nint _native;
    private bool _processing;
    private int _nextId;
    private Dictionary<int, TrayMenuItem> _commands = [];
    private EventHandler? _doubleClick;

    public event EventHandler<string>? Error;

    /// <summary>Windows-only double-click event. Subscribing delays the single-click menu by the system double-click interval.</summary>
    public event EventHandler? DoubleClick
    {
        add
        {
            VerifyAccess();
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Tray double-click events currently require Windows.");
            if (value is null)
                return;
            if (_doubleClick is null)
                Check(NativeMethods.TraySetDoubleClick(_native, 1));
            _doubleClick += value;
        }
        remove
        {
            VerifyAccess();
            var remaining = _doubleClick - value;
            if (_doubleClick is not null && remaining is null)
                Check(NativeMethods.TraySetDoubleClick(_native, 0));
            _doubleClick = remaining;
        }
    }

    public TrayIcon(TrayOptions? options = null)
    {
        options ??= new TrayOptions();
        TrayOptions.ValidateToolTip(options.ToolTip);
        TrayOptions.ValidateIconPath(options.IconPath);
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("Tray icons support Windows, macOS and Linux.");
        if (OperatingSystem.IsWindows() && Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("Create the tray on an STA thread. Use [STAThread] on Main.");
        NativeMethods.EnsureInitialized();
        if (NativeMethods.AbiVersion() != 5)
            throw new InvalidOperationException("The tray requires native bridge ABI 5. Rebuild the native library.");
        _context = GCHandle.Alloc(_callbacks);
        try
        {
            _native = NativeMethods.TrayCreate(options.ToolTip, options.IconPath ?? string.Empty,
                options.IsTemplateIcon ? 1 : 0, &OnNativeEvent, GCHandle.ToIntPtr(_context));
            if (_native == 0)
                throw NativeMethods.Error();
        }
        finally
        {
            if (_native == 0)
                _context.Free();
        }
        BrowserRuntime.Current.Register(this);
    }

    /// <summary>Replaces the complete menu atomically. Old queued menu commands are ignored.</summary>
    public void SetMenu(IEnumerable<TrayMenuItem> items)
    {
        VerifyAccess();
        var snapshot = TrayMenuSnapshot.Create(items, _nextId);
        var entries = new NativeMethods.TrayMenuEntry[snapshot.Entries.Count];
        try
        {
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = snapshot.Entries[i];
                entries[i] = new NativeMethods.TrayMenuEntry
                {
                    Id = entry.Id,
                    ParentId = entry.ParentId,
                    Flags = entry.Flags,
                    Text = Marshal.StringToCoTaskMemUTF8(entry.Text)
                };
            }
            fixed (NativeMethods.TrayMenuEntry* pointer = entries)
                Check(NativeMethods.TraySetMenu(_native, pointer, entries.Length));
            _commands = snapshot.Commands;
            _nextId = snapshot.NextId;
        }
        finally
        {
            foreach (var entry in entries)
                Marshal.FreeCoTaskMem(entry.Text);
        }
    }

    public void SetToolTip(string toolTip)
    {
        VerifyAccess();
        TrayOptions.ValidateToolTip(toolTip);
        Check(NativeMethods.TraySetToolTip(_native, toolTip));
    }

    /// <summary>Uses a rounded, owner-drawn Windows menu matching the supplied application theme.</summary>
    public void SetMenuTheme(bool dark)
    {
        VerifyAccess();
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Custom tray menu themes currently require Windows.");
        Check(NativeMethods.TraySetMenuTheme(_native, dark ? 1 : 0));
    }

    /// <summary>Sets the tray image. On macOS, null restores the current application icon in full color.</summary>
    public void SetIcon(string? iconPath, bool isTemplateIcon = true)
    {
        VerifyAccess();
        TrayOptions.ValidateIconPath(iconPath);
        Check(NativeMethods.TraySetIcon(_native, iconPath ?? string.Empty, isTemplateIcon ? 1 : 0));
    }

    /// <summary>Runs a tray-only application until this icon is disposed or cancellation is requested.</summary>
    public void Run(CancellationToken cancellationToken = default)
    {
        VerifyAccess();
        BrowserRuntime.Current.Run(() => _native != 0, cancellationToken);
    }

    /// <summary>Dispatches tray events on the creating thread; GTK events are also pumped on Linux.</summary>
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
            if (_callbacks.Fault is { } fault)
            {
                _callbacks.Fault = null;
                ExceptionDispatchInfo.Capture(fault).Throw();
            }
            for (int i = 0; i < UiWorkQueue.DispatchBudget && _native != 0
                && _callbacks.Events.TryDequeue(out var notification); i++)
            {
                if (notification.Id == 0)
                {
                    if (Error is { } handler)
                        handler(this, notification.Error);
                    else
                        throw new InvalidOperationException(notification.Error);
                }
                else if (notification.Id == -1)
                    _doubleClick?.Invoke(this, EventArgs.Empty);
                else if (_commands.TryGetValue(notification.Id, out var item))
                    item.InvokeClick();
            }
        }
        finally { _processing = false; }
    }

    public void Dispose()
    {
        if (_native == 0)
            return;
        VerifyAccess();
        NativeMethods.TrayDestroy(_native);
        _native = 0;
        BrowserRuntime.Current.Unregister(this);
        _context.Free();
        _commands.Clear();
        _doubleClick = null;
    }

    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Tray operations must run on the creating UI thread.");
        ObjectDisposedException.ThrowIf(_native == 0, this);
    }

    private static void Check(int result)
    {
        if (result == 0)
            throw NativeMethods.Error();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeEvent(nint context, int id, nint error)
    {
        var state = (CallbackState)GCHandle.FromIntPtr(context).Target!;
        try { state.Events.Enqueue((id, Marshal.PtrToStringUTF8(error) ?? string.Empty)); }
        catch (Exception exception) { state.Fault = exception; }
    }
}
