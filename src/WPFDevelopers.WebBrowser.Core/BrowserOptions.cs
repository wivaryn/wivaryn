namespace WPFDevelopers.WebBrowser;

public sealed class BrowserOptions
{
    public string Title { get; init; } = "WPFDevelopers WebBrowser";
    public int Width { get; init; } = 1024;
    public int Height { get; init; } = 768;
    public bool EnableDeveloperTools { get; init; }

    // WebView2 needs a writable profile location even when the executable is installed read-only.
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
    }
}
