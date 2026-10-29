using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace WPFDevelopers.WebBrowser;

/// <summary>A native tray icon with user-defined menus; no browser or Avalonia instance is required.</summary>
public sealed unsafe class TrayIcon : IDisposable
{
    private sealed class CallbackState
    {
        internal readonly ConcurrentQueue<(int Id, string Error)> Events = new();
        internal Exception? Fault;
    }

    [ThreadStatic]
    private static HashSet<TrayIcon>? _threadIcons;

    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly CallbackState _callbacks = new();
    private GCHandle _context;
    private nint _native;
    private bool _processing;
    private int _nextId;
    private Dictionary<int, TrayMenuItem> _commands = [];

    public event EventHandler<string>? Error;

    public TrayIcon(TrayOptions? options = null)
    {
        options ??= new TrayOptions();
        TrayOptions.ValidateToolTip(options.ToolTip);
        TrayOptions.ValidateIconPath(options.IconPath);
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("Tray icons support Windows, macOS and Linux.");
        if (OperatingSystem.IsWindows() && Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("Create the tray on an STA thread. Use [STAThread] on Main.");
        if (NativeMethods.AbiVersion() != 2)
            throw new InvalidOperationException("The tray requires native bridge ABI 2. Rebuild the native library.");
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
        (_threadIcons ??= []).Add(this);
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
        while (_native != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Check(NativeMethods.Poll(0, 1));
            DispatchPendingEvents();
        }
    }

    /// <summary>Dispatches menu events on the creating thread; GTK events are also pumped on Linux.</summary>
    public void ProcessEvents()
    {
        VerifyAccess();
        if (_processing)
            return;
        _processing = true;
        try
        {
            if (OperatingSystem.IsLinux())
                Check(NativeMethods.Poll(0, 0));
            if (_callbacks.Fault is { } fault)
            {
                _callbacks.Fault = null;
                ExceptionDispatchInfo.Capture(fault).Throw();
            }
            while (_native != 0 && _callbacks.Events.TryDequeue(out var notification))
            {
                if (notification.Id == 0)
                {
                    if (Error is { } handler)
                        handler(this, notification.Error);
                    else
                        throw new InvalidOperationException(notification.Error);
                }
                else if (_commands.TryGetValue(notification.Id, out var item))
                    item.InvokeClick();
            }
        }
        finally { _processing = false; }
    }

    internal static void DispatchPendingEvents()
    {
        if (_threadIcons is not { Count: > 0 } icons)
            return;
        foreach (var icon in icons.ToArray())
            if (icon._native != 0)
                icon.ProcessEvents();
    }

    public void Dispose()
    {
        if (_native == 0)
            return;
        VerifyAccess();
        NativeMethods.TrayDestroy(_native);
        _native = 0;
        _threadIcons?.Remove(this);
        _context.Free();
        _commands.Clear();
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
