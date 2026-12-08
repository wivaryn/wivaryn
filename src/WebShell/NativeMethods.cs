using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace WPFDevelopers.WebBrowser;

internal static unsafe partial class NativeMethods
{
    private const string Library = "wpfdevelopers_webbrowser";

    [LibraryImport(Library, EntryPoint = "wb_abi_version")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int AbiVersion();

    [LibraryImport(Library, EntryPoint = "wb_features")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int Features();

    [LibraryImport(Library, EntryPoint = "wb_app_configure", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int AppConfigure(nint browser, string origin, string script);

    [LibraryImport(Library, EntryPoint = "wb_app_resource", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int AppResource(nint browser, string path, string contentType, byte* bytes, int length);

    [LibraryImport(Library, EntryPoint = "wb_app_reply", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int AppReply(nint browser, ulong epoch, string json);

    [LibraryImport(Library, EntryPoint = "wb_last_error")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint LastError();

    [LibraryImport(Library, EntryPoint = "wb_create", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint Create(nint parent, string title, int width, int height,
        int developerTools, int defaultContextMenu, string userDataDirectory,
        delegate* unmanaged[Cdecl]<nint, int, nint, void> callback, nint context);

    [LibraryImport(Library, EntryPoint = "wb_create_linux_desktop", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint CreateLinuxDesktop(string applicationId, string title, int width, int height,
        int developerTools, int defaultContextMenu, string userDataDirectory,
        delegate* unmanaged[Cdecl]<nint, int, nint, void> callback, nint context);

    [LibraryImport(Library, EntryPoint = "wb_create_centered", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint CreateCentered(nint parent, string title, int width, int height,
        int developerTools, int defaultContextMenu, string userDataDirectory,
        delegate* unmanaged[Cdecl]<nint, int, nint, void> callback, nint context);

    [LibraryImport(Library, EntryPoint = "wb_handle")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint Handle(nint browser);

    [LibraryImport(Library, EntryPoint = "wb_window_set_chrome")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int WindowSetChrome(nint browser, int custom);

    [LibraryImport(Library, EntryPoint = "wb_window_action")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int WindowAction(nint browser, int action, int argument);

    [LibraryImport(Library, EntryPoint = "wb_window_state")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int WindowState(nint browser);

    [LibraryImport(Library, EntryPoint = "wb_window_set_icon", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int WindowSetIcon(nint browser, string path);

    [LibraryImport(Library, EntryPoint = "wb_window_set_theme")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int WindowSetTheme(nint browser, int dark, uint backgroundRgb, int followSystem);

    [LibraryImport(Library, EntryPoint = "wb_navigate", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int Navigate(nint browser, string content, int isHtml);

    [LibraryImport(Library, EntryPoint = "wb_execute", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int Execute(nint browser, string script);

    [LibraryImport(Library, EntryPoint = "wb_poll")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int Poll(nint browser, int wait);

    [LibraryImport(Library, EntryPoint = "wb_is_open")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int IsOpen(nint browser);

    [LibraryImport(Library, EntryPoint = "wb_close")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void Close(nint browser);

    [LibraryImport(Library, EntryPoint = "wb_destroy")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void Destroy(nint browser);

    [StructLayout(LayoutKind.Sequential)]
    internal struct TrayMenuEntry
    {
        internal int Id;
        internal int ParentId;
        internal int Flags;
        internal nint Text;
    }

    [LibraryImport(Library, EntryPoint = "wb_tray_create", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint TrayCreate(string toolTip, string iconPath, int isTemplate,
        delegate* unmanaged[Cdecl]<nint, int, nint, void> callback, nint context);

    [LibraryImport(Library, EntryPoint = "wb_tray_set_menu")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int TraySetMenu(nint tray, TrayMenuEntry* items, int count);

    [LibraryImport(Library, EntryPoint = "wb_tray_set_menu_theme")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int TraySetMenuTheme(nint tray, int dark);

    [LibraryImport(Library, EntryPoint = "wb_tray_set_double_click")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int TraySetDoubleClick(nint tray, int enabled);

    [LibraryImport(Library, EntryPoint = "wb_tray_set_tooltip", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int TraySetToolTip(nint tray, string toolTip);

    [LibraryImport(Library, EntryPoint = "wb_tray_set_icon", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int TraySetIcon(nint tray, string iconPath, int isTemplate);

    [LibraryImport(Library, EntryPoint = "wb_tray_destroy")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void TrayDestroy(nint tray);

    internal static InvalidOperationException Error() => new(
        Marshal.PtrToStringUTF8(LastError()) ?? "The native WebView operation failed.");
}
