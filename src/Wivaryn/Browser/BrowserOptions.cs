using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text;

namespace Wivaryn;

public sealed class BrowserOptions
{
    [JsonPropertyName("title")]
    public string Title { get; set; } = "Wivaryn";
    [JsonPropertyName("width")]
    public int Width { get; set; } = 1024;
    [JsonPropertyName("height")]
    public int Height { get; set; } = 768;
    [JsonPropertyName("enableDeveloperTools")]
    public bool EnableDeveloperTools { get; set; }
    [JsonPropertyName("enableDefaultContextMenu")]
    public bool EnableDefaultContextMenu { get; set; } = true;
    /// <summary>Opens user-activated HTTP(S) links in the system browser instead of this WebView.</summary>
    [JsonPropertyName("openExternalLinksInBrowser")]
    public bool OpenExternalLinksInBrowser { get; set; } = true;
    /// <summary>Lets a standalone Windows page draw its title bar while retaining the native resize frame.</summary>
    [JsonPropertyName("useCustomTitleBar")]
    public bool UseCustomTitleBar { get; set; }

    /// <summary>Linux standalone application ID matching an installed .desktop filename, without its extension.</summary>
    [JsonPropertyName("linuxApplicationId")]
    public string? LinuxApplicationId { get; set; }

    /// <summary>Standalone window icon path: ICO on Windows, a GdkPixbuf-supported image on Linux.</summary>
    [JsonPropertyName("icon")]
    public string? IconPath { get; set; }

    /// <summary>Windows standalone window icon path. Overrides IconPath on Windows.</summary>
    [JsonPropertyName("winIcon")]
    public string? WindowsIconPath { get; set; }

    // Keep reading the previous JSON name while serializing only the canonical winIcon key.
    [JsonPropertyName("windowsIcon")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyWindowsIconPath
    {
        get => null;
        set
        {
            if (WindowsIconPath is null)
                WindowsIconPath = value;
        }
    }

    /// <summary>Linux standalone window icon path. Overrides IconPath on Linux.</summary>
    [JsonPropertyName("linuxIcon")]
    public string? LinuxIconPath { get; set; }

    /// <summary>macOS Dock icon path. Overrides IconPath on macOS.</summary>
    [JsonPropertyName("macIcon")]
    public string? MacIconPath { get; set; }

    // Keep the established profile path across the rename; WebView2 also needs it writable.
    [JsonPropertyName("userDataDirectory")]
    public string UserDataDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WPFDevelopers.WebBrowser", "WebView2");

    /// <summary>Loads window options from a JSON file. Relative paths are resolved beside the app first.</summary>
    public static BrowserOptions Load(string path = "wivaryn.json")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string fullPath = Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : ResolveRelativePath(path);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("The Wivaryn JSON configuration file was not found.", fullPath);

        string json;
        try
        {
            json = File.ReadAllText(fullPath);
            var options = JsonSerializer.Deserialize(json, BrowserOptionsJsonContext.Default.BrowserOptions)
                ?? throw new InvalidDataException("The Wivaryn JSON configuration cannot be null.");
            options.Validate();
            ResolveIconPath(fullPath, options, nameof(options.IconPath), value => options.IconPath = value);
            ResolveIconPath(fullPath, options, nameof(options.WindowsIconPath), value => options.WindowsIconPath = value);
            ResolveIconPath(fullPath, options, nameof(options.LinuxIconPath), value => options.LinuxIconPath = value);
            ResolveIconPath(fullPath, options, nameof(options.MacIconPath), value => options.MacIconPath = value);
            return options;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Invalid Wivaryn JSON configuration: {fullPath}", exception);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException($"Invalid Wivaryn JSON configuration encoding: {fullPath}", exception);
        }
    }

    private static string ResolveRelativePath(string path)
    {
        string besideApp = Path.Combine(AppContext.BaseDirectory, path);
        if (File.Exists(besideApp))
            return Path.GetFullPath(besideApp);
        return Path.GetFullPath(path);
    }

    private static void ResolveIconPath(string configPath, BrowserOptions options, string propertyName,
        Action<string> setPath)
    {
        string? path = propertyName switch
        {
            nameof(IconPath) => options.IconPath,
            nameof(WindowsIconPath) => options.WindowsIconPath,
            nameof(LinuxIconPath) => options.LinuxIconPath,
            nameof(MacIconPath) => options.MacIconPath,
            _ => null
        };
        if (path is not null && !Path.IsPathRooted(path))
        {
            setPath(Path.GetFullPath(Path.Combine(
                Path.GetDirectoryName(configPath) ?? AppContext.BaseDirectory,
                path)));
        }
    }

    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Title);
        ArgumentException.ThrowIfNullOrWhiteSpace(UserDataDirectory);
        if (Title.Contains('\0') || UserDataDirectory.Contains('\0'))
            throw new ArgumentException("Title and user data directory cannot contain embedded null characters.");
        if (LinuxApplicationId is not null && LinuxApplicationId.Contains('\0'))
            throw new ArgumentException("Linux application ID cannot contain embedded null characters.", nameof(LinuxApplicationId));
        if (IconPath is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(IconPath);
            if (IconPath.Contains('\0'))
                throw new ArgumentException("The icon path cannot contain embedded null characters.", nameof(IconPath));
        }
        foreach ((string? path, string name) in
            new[] { (WindowsIconPath, nameof(WindowsIconPath)), (LinuxIconPath, nameof(LinuxIconPath)),
                (MacIconPath, nameof(MacIconPath)) })
        {
            if (path is not null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(path);
                if (path.Contains('\0'))
                    throw new ArgumentException("The icon path cannot contain embedded null characters.", name);
            }
        }
        if (Width <= 0 || Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(Width), "Window dimensions must be positive.");
        if (LinuxApplicationId is not null &&
            (string.IsNullOrWhiteSpace(LinuxApplicationId) || LinuxApplicationId.Contains('\0')))
            throw new ArgumentException("Linux application ID cannot be empty or contain null characters.");
    }
}
