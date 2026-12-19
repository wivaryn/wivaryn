namespace Wivaryn;

public sealed class TrayOptions
{
    public string ToolTip { get; init; } = "Wivaryn";

    /// <summary>Absolute .ico path on Windows, image path on macOS, PNG path on Linux; null uses the application icon on macOS and a system icon on other platforms.</summary>
    public string? IconPath { get; init; }

    /// <summary>Renders a custom macOS image as a template, adapting to light and dark menu bars. Ignored when IconPath is null.</summary>
    public bool IsTemplateIcon { get; init; } = true;

    internal static void ValidateToolTip(string toolTip)
    {
        ArgumentNullException.ThrowIfNull(toolTip);
        if (toolTip.Contains('\0') || toolTip.Length > 127)
            throw new ArgumentException("Tooltips must contain at most 127 UTF-16 characters and no null characters.", nameof(toolTip));
    }

    internal static void ValidateIconPath(string? path)
    {
        if (path is null)
            return;
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0') || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("The tray icon must use an absolute file path without null characters.", nameof(path));
        if (!File.Exists(path))
            throw new FileNotFoundException("The tray icon file does not exist.", path);
    }
}
