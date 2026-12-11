using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Wivaryn;

/// <summary>Icon shown by <see cref="NativeMessageBox"/>.</summary>
public enum NativeMessageBoxIcon
{
    Information,
    Warning,
    Error
}

/// <summary>Displays a modal message using the current platform's native alert mechanism.</summary>
public static class NativeMessageBox
{
    /// <summary>Displays a message and blocks until the user dismisses it.</summary>
    /// <param name="message">Message text to display.</param>
    /// <param name="title">Dialog title.</param>
    /// <param name="icon">Dialog severity icon.</param>
    public static void Show(
        string message,
        string title = "Wivaryn",
        NativeMessageBoxIcon icon = NativeMessageBoxIcon.Information)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (message.Contains('\0'))
            throw new ArgumentException("Message cannot contain embedded null characters.", nameof(message));
        if (title.Contains('\0'))
            throw new ArgumentException("Title cannot contain embedded null characters.", nameof(title));
        if (!Enum.IsDefined(icon))
            throw new ArgumentOutOfRangeException(nameof(icon));

        if (OperatingSystem.IsWindows())
        {
            ShowWindows(message, title, icon);
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            string alertType = icon switch
            {
                NativeMessageBoxIcon.Information => "informational",
                NativeMessageBoxIcon.Warning => "warning",
                _ => "critical"
            };
            if (!TryRun("/usr/bin/osascript", "-e",
                $"display alert \"{EscapeAppleScript(title)}\" message \"{EscapeAppleScript(message)}\" as {alertType}"))
                Console.Error.WriteLine("Unable to display a native message box.");
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            string zenityIcon = icon switch
            {
                NativeMessageBoxIcon.Information => "--info",
                NativeMessageBoxIcon.Warning => "--warning",
                _ => "--error"
            };
            string kdialogIcon = icon switch
            {
                NativeMessageBoxIcon.Information => "--msgbox",
                NativeMessageBoxIcon.Warning => "--sorry",
                _ => "--error"
            };
            if (!TryRun("zenity", zenityIcon, "--no-markup", "--title", title, "--text", message)
                && !TryRun("kdialog", kdialogIcon, message, "--title", title))
                Console.Error.WriteLine("Unable to display a native message box; install zenity or kdialog in the Linux desktop environment.");
            return;
        }

        throw new PlatformNotSupportedException("Native message boxes are supported on Windows, macOS and Linux.");
    }

    internal static void ShowStartupFailure(string error)
    {
        string guidance = OperatingSystem.IsWindows()
            ? "请确认已安装 Microsoft Edge WebView2 Runtime。"
            : OperatingSystem.IsLinux()
                ? "请确认已安装 WebKitGTK 4.1 运行时。"
                : "macOS 使用系统自带的 WKWebView；请确认系统组件可用。";
        Show($"浏览器组件无法使用。\n\n{error}\n\n{guidance}",
            "Wivaryn 浏览器启动失败", NativeMessageBoxIcon.Error);
    }

    [SupportedOSPlatform("windows")]
    private static void ShowWindows(string message, string title, NativeMessageBoxIcon icon)
    {
        uint type = icon switch
        {
            NativeMessageBoxIcon.Information => 0x40,
            NativeMessageBoxIcon.Warning => 0x30,
            _ => 0x10
        };
        MessageBoxW(0, message, title, type);
    }

    private static bool TryRun(string fileName, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        try
        {
            using Process? process = Process.Start(startInfo);
            if (process is null)
                return false;
            process.WaitForExit();
            if (process.ExitCode != 0)
                Console.Error.WriteLine($"Native message box process '{fileName}' exited with code {process.ExitCode}.");
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    private static string EscapeAppleScript(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(nint window, string text, string caption, uint type);
}
