using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Wivaryn.Cli;

internal sealed class MacAppBundle
{
    private readonly string _assemblyName;
    private readonly string _displayName;
    private readonly string _bundleIdentifier;
    private readonly string _outputDirectory;
    private readonly string _publishDirectory;
    private readonly string? _iconPath;

    private MacAppBundle(string assemblyName, string displayName, string bundleIdentifier,
        string outputDirectory, string publishDirectory, string? iconPath)
    {
        _assemblyName = assemblyName;
        _displayName = displayName;
        _bundleIdentifier = bundleIdentifier;
        _outputDirectory = outputDirectory;
        _publishDirectory = publishDirectory;
        _iconPath = iconPath;
    }

    internal string BundlePath => Path.Combine(_outputDirectory, _assemblyName + ".app");
    internal string PublishDirectory => _publishDirectory;

    internal static bool HasExplicitNonMacOSRuntime(string[] args)
    {
        for (int i = 1; i < args.Length; i++)
        {
            string? runtime = null;
            if (args[i] is "-r" or "--runtime")
            {
                if (++i < args.Length)
                    runtime = args[i];
            }
            else if (args[i].StartsWith("--runtime=", StringComparison.Ordinal))
                runtime = args[i]["--runtime=".Length..];
            else if (args[i].StartsWith("-p:RuntimeIdentifier=", StringComparison.OrdinalIgnoreCase))
                runtime = args[i]["-p:RuntimeIdentifier=".Length..];

            if (runtime is not null && !runtime.StartsWith("osx-", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    internal static MacAppBundle Create(string[] args, string workingDirectory)
    {
        string projectPath = FindProjectPath(args, workingDirectory);
        string projectDirectory = Path.GetDirectoryName(projectPath)!;
        string projectName = Path.GetFileNameWithoutExtension(projectPath);
        string assemblyName = ReadAssemblyName(projectPath) ?? projectName;
        if (assemblyName != Path.GetFileName(assemblyName))
            throw new InvalidDataException("The project AssemblyName must be a file name to create a macOS app bundle.");

        string configPath = Path.Combine(projectDirectory, "wivaryn.json");
        string displayName = assemblyName;
        string? iconPath = null;
        string? bundleIdentifier = null;
        if (File.Exists(configPath))
        {
            using JsonDocument config = JsonDocument.Parse(File.ReadAllText(configPath));
            JsonElement root = config.RootElement;
            displayName = ReadString(root, "title") ?? displayName;
            string? configuredIcon = ReadString(root, "macIcon") ?? ReadString(root, "icon");
            if (configuredIcon is not null)
            {
                iconPath = Path.GetFullPath(configuredIcon, projectDirectory);
                if (!File.Exists(iconPath))
                    throw new FileNotFoundException("The configured macOS icon file was not found.", iconPath);
            }
            string? linuxApplicationId = ReadString(root, "linuxApplicationId");
            if (linuxApplicationId is not null &&
                Regex.IsMatch(linuxApplicationId, @"^[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+$"))
                bundleIdentifier = linuxApplicationId;
        }

        if (string.IsNullOrWhiteSpace(displayName))
            throw new InvalidDataException("The application title in wivaryn.json cannot be empty.");

        bundleIdentifier ??= "com.wivaryn." + NormalizeBundleSegment(assemblyName);
        string outputDirectory = GetOutputDirectory(args, workingDirectory, projectDirectory);
        string publishDirectory = Path.Combine(Path.GetTempPath(), "wivaryn-publish-" + Guid.NewGuid().ToString("N"));
        return new MacAppBundle(assemblyName, displayName, bundleIdentifier,
            outputDirectory, publishDirectory, iconPath);
    }

    internal void UseTemporaryPublishDirectory(ProcessStartInfo startInfo)
    {
        for (int i = 0; i < startInfo.ArgumentList.Count; i++)
        {
            string argument = startInfo.ArgumentList[i];
            if (argument is "-o" or "--output")
            {
                startInfo.ArgumentList.RemoveAt(i);
                if (i >= startInfo.ArgumentList.Count)
                    throw new ArgumentException($"The {argument} option requires a directory.");
                startInfo.ArgumentList.RemoveAt(i);
                i--;
            }
            else if (argument.StartsWith("--output=", StringComparison.Ordinal) ||
                     argument.StartsWith("-o=", StringComparison.Ordinal))
            {
                startInfo.ArgumentList.RemoveAt(i--);
            }
        }

        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(_publishDirectory);
    }

    [SupportedOSPlatform("macOS")]
    internal void CreateBundle()
    {
        if (!Directory.Exists(_publishDirectory))
            throw new DirectoryNotFoundException($"The macOS publish output was not created: {_publishDirectory}");

        string stagingBundle = BundlePath + ".staging-" + Guid.NewGuid().ToString("N");
        string contentsDirectory = Path.Combine(stagingBundle, "Contents");
        string executableDirectory = Path.Combine(contentsDirectory, "MacOS");
        string resourcesDirectory = Path.Combine(contentsDirectory, "Resources");
        try
        {
            CopyDirectory(_publishDirectory, executableDirectory);
            string executablePath = Path.Combine(executableDirectory, _assemblyName);
            if (!File.Exists(executablePath))
                throw new FileNotFoundException(
                    $"The published macOS executable was not found: {executablePath}. Check the project AssemblyName.");
            File.SetUnixFileMode(executablePath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

            Directory.CreateDirectory(resourcesDirectory);
            bool hasIcon = _iconPath is not null;
            if (hasIcon)
                CreateIconSet(_iconPath!, resourcesDirectory);
            CreateInfoPlist(_assemblyName, _displayName, _bundleIdentifier, hasIcon)
                .Save(Path.Combine(contentsDirectory, "Info.plist"));
            ReplaceBundle(stagingBundle);
            Console.WriteLine($"Created macOS app: {BundlePath}");
        }
        finally
        {
            if (Directory.Exists(stagingBundle))
                Directory.Delete(stagingBundle, recursive: true);
        }
    }

    internal void CleanupPublishDirectory()
    {
        if (Directory.Exists(_publishDirectory))
            Directory.Delete(_publishDirectory, recursive: true);
    }

    private void ReplaceBundle(string stagingBundle)
    {
        Directory.CreateDirectory(_outputDirectory);
        if (File.Exists(BundlePath))
            throw new IOException($"The app bundle output path is a file: {BundlePath}");

        string? backupBundle = null;
        if (Directory.Exists(BundlePath))
        {
            backupBundle = BundlePath + ".backup-" + Guid.NewGuid().ToString("N");
            Directory.Move(BundlePath, backupBundle);
        }

        try
        {
            Directory.Move(stagingBundle, BundlePath);
        }
        catch
        {
            if (backupBundle is not null && Directory.Exists(backupBundle))
                Directory.Move(backupBundle, BundlePath);
            throw;
        }

        if (backupBundle is not null)
            Directory.Delete(backupBundle, recursive: true);
    }

    private void CreateIconSet(string iconPath, string resourcesDirectory)
    {
        (int width, int height) = GetImageDimensions(iconPath);
        if (width != height)
            throw new InvalidDataException(
                $"The macOS app icon must be square, but the configured image is {width} x {height}: {iconPath}");

        string iconsetDirectory = Path.Combine(resourcesDirectory, "AppIcon.iconset");
        Directory.CreateDirectory(iconsetDirectory);
        foreach (int size in new[] { 16, 32, 128, 256, 512 })
        {
            ResizeIcon(iconPath, iconsetDirectory, size, size, $"icon_{size}x{size}.png");
            ResizeIcon(iconPath, iconsetDirectory, size * 2, size * 2, $"icon_{size}x{size}@2x.png");
        }

        RunTool("iconutil", "-c", "icns", iconsetDirectory,
            "-o", Path.Combine(resourcesDirectory, "AppIcon.icns"));
        Directory.Delete(iconsetDirectory, recursive: true);
    }

    private static (int Width, int Height) GetImageDimensions(string path)
    {
        string output = RunTool("sips", "-g", "pixelWidth", "-g", "pixelHeight", path);
        Match width = Regex.Match(output, @"pixelWidth:\s*(\d+)");
        Match height = Regex.Match(output, @"pixelHeight:\s*(\d+)");
        if (!width.Success || !height.Success)
            throw new InvalidDataException($"Could not read the macOS app icon dimensions: {path}");
        return (int.Parse(width.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(height.Groups[1].Value, CultureInfo.InvariantCulture));
    }

    private static void ResizeIcon(string source, string destinationDirectory, int size, int doubledSize,
        string fileName)
    {
        RunTool("sips", "-s", "format", "png", "-z",
            size.ToString(CultureInfo.InvariantCulture), doubledSize.ToString(CultureInfo.InvariantCulture), source,
            "--out", Path.Combine(destinationDirectory, fileName));
    }

    internal static XDocument CreateInfoPlist(string assemblyName, string displayName,
        string bundleIdentifier, bool hasIcon)
    {
        var entries = new List<object>
        {
            new XElement("key", "CFBundleDevelopmentRegion"), new XElement("string", "en"),
            new XElement("key", "CFBundleExecutable"), new XElement("string", assemblyName),
            new XElement("key", "CFBundleIdentifier"), new XElement("string", bundleIdentifier),
            new XElement("key", "CFBundleInfoDictionaryVersion"), new XElement("string", "6.0"),
            new XElement("key", "CFBundleName"), new XElement("string", displayName),
            new XElement("key", "CFBundleDisplayName"), new XElement("string", displayName),
            new XElement("key", "CFBundlePackageType"), new XElement("string", "APPL"),
            new XElement("key", "CFBundleShortVersionString"), new XElement("string", "1.0"),
            new XElement("key", "CFBundleVersion"), new XElement("string", "1"),
            new XElement("key", "NSHighResolutionCapable"), new XElement("true")
        };
        if (hasIcon)
        {
            entries.Add(new XElement("key", "CFBundleIconFile"));
            entries.Add(new XElement("string", "AppIcon"));
        }

        return new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XDocumentType("plist", "-//Apple//DTD PLIST 1.0//EN",
                "http://www.apple.com/DTDs/PropertyList-1.0.dtd", null),
            new XElement("plist", new XAttribute("version", "1.0"), new XElement("dict", entries)));
    }

    private static string RunTool(string fileName, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start {fileName}.");
        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"{fileName} failed with exit code {process.ExitCode}: {error.Trim()}");
        return output;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static string FindProjectPath(string[] args, string workingDirectory)
    {
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--project")
            {
                if (++i >= args.Length)
                    throw new ArgumentException("The --project option requires a .csproj path.");
                return ResolveProjectPath(args[i], workingDirectory);
            }
            if (args[i].StartsWith("--project=", StringComparison.Ordinal))
                return ResolveProjectPath(args[i]["--project=".Length..], workingDirectory);
            if (Path.GetExtension(args[i]).Equals(".csproj", StringComparison.OrdinalIgnoreCase))
                return ResolveProjectPath(args[i], workingDirectory);
        }

        string[] projects = Directory.GetFiles(workingDirectory, "*.csproj", SearchOption.TopDirectoryOnly);
        if (projects.Length == 1)
            return projects[0];
        throw new InvalidOperationException(
            projects.Length == 0
                ? "Run `dotnet wivaryn build` from a directory containing a .csproj, or specify --project."
                : "Multiple .csproj files were found. Specify the application project with --project.");
    }

    private static string ResolveProjectPath(string path, string workingDirectory)
    {
        string projectPath = Path.GetFullPath(path, workingDirectory);
        if (!File.Exists(projectPath) ||
            !Path.GetExtension(projectPath).Equals(".csproj", StringComparison.OrdinalIgnoreCase))
            throw new FileNotFoundException("The macOS app bundle project must be an existing .csproj file.", projectPath);
        return projectPath;
    }

    private static string? ReadAssemblyName(string projectPath)
    {
        XDocument project = XDocument.Load(projectPath);
        string? assemblyName = project.Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "AssemblyName")?.Value.Trim();
        return string.IsNullOrEmpty(assemblyName) || assemblyName.Contains("$(", StringComparison.Ordinal)
            ? null
            : assemblyName;
    }

    private static string GetOutputDirectory(string[] args, string workingDirectory, string projectDirectory)
    {
        string? configuredOutput = null;
        for (int i = 1; i < args.Length; i++)
        {
            string argument = args[i];
            if (argument is "-o" or "--output")
            {
                if (++i >= args.Length)
                    throw new ArgumentException($"The {argument} option requires a directory.");
                configuredOutput = args[i];
            }
            else if (argument.StartsWith("--output=", StringComparison.Ordinal))
                configuredOutput = argument["--output=".Length..];
            else if (argument.StartsWith("-o=", StringComparison.Ordinal))
                configuredOutput = argument["-o=".Length..];
        }

        return Path.GetFullPath(configuredOutput ?? "publish",
            configuredOutput is null ? projectDirectory : workingDirectory);
    }

    private static string NormalizeBundleSegment(string value)
    {
        string normalized = Regex.Replace(value.ToLowerInvariant(), "[^a-z0-9-]+", "-").Trim('-');
        return normalized.Length == 0 ? "application" : normalized;
    }

    private static string? ReadString(JsonElement root, string propertyName) =>
        root.ValueKind == JsonValueKind.Object &&
        root.TryGetProperty(propertyName, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
