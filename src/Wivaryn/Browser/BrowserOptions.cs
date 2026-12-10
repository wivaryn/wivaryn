namespace Wivaryn;

public sealed class BrowserOptions
{
    public string Title { get; init; } = "Wivaryn";
    public int Width { get; init; } = 1024;
    public int Height { get; init; } = 768;
    public bool EnableDeveloperTools { get; init; }
    public bool EnableDefaultContextMenu { get; init; } = true;
    /// <summary>Opens user-activated HTTP(S) links in the system browser instead of this WebView.</summary>
    public bool OpenExternalLinksInBrowser { get; init; } = true;
    /// <summary>Lets a standalone Windows page draw its title bar while retaining the native resize frame.</summary>
    public bool UseCustomTitleBar { get; init; }

    /// <summary>Creates a standalone Windows window centered on the cursor monitor before first showing it.
    /// Uses physical pixels and caps dimensions to 90% of the monitor work area. Default is false.</summary>
    public bool CenterOnCursorScreen { get; init; }

    /// <summary>Linux standalone application ID matching an installed .desktop filename, without its extension.</summary>
    public string? LinuxApplicationId { get; init; }

    // Keep the established profile path across the rename; WebView2 also needs it writable.
    public string UserDataDirectory { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WPFDevelopers.WebBrowser", "WebView2");

    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Title);
        ArgumentException.ThrowIfNullOrWhiteSpace(UserDataDirectory);
        if (Title.Contains('\0') || UserDataDirectory.Contains('\0'))
            throw new ArgumentException("Title and user data directory cannot contain embedded null characters.");
        if (Width <= 0 || Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(Width), "Window dimensions must be positive.");
        if (LinuxApplicationId is not null &&
            (string.IsNullOrWhiteSpace(LinuxApplicationId) || LinuxApplicationId.Contains('\0')))
            throw new ArgumentException("Linux application ID cannot be empty or contain null characters.");
    }
}
