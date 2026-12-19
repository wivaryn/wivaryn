using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Wivaryn.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] is "-v" or "--version")
        {
            var metadata = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .ToDictionary(attribute => attribute.Key, attribute => attribute.Value);
            Console.WriteLine($"Wivaryn CLI: {metadata["WivarynCliVersion"]}");
            Console.WriteLine($"Wivaryn: {metadata["WivarynVersion"]}");
            return 0;
        }

        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            Console.WriteLine("Usage: dotnet wivaryn <dev|build> [dotnet arguments]");
            Console.WriteLine("   or: dotnet wivaryn --version");
            Console.WriteLine("   or: dotnet wivaryn -v");
            Console.WriteLine("Example: dotnet wivaryn dev");
            Console.WriteLine("Example: dotnet wivaryn build -devtools");
            Console.WriteLine("macOS builds with -devtools use private WebKit APIs and are not suitable for the Mac App Store.");
            return args.Length == 0 ? 1 : 0;
        }

        if (args[0] == "dev" && args.Skip(1).Any(IsDeveloperToolsOption))
        {
            Console.Error.WriteLine("The -devtools option is only supported with the build command.");
            return 1;
        }

        ProcessStartInfo? startInfo = CreateStartInfo(args);
        if (startInfo is null)
        {
            Console.Error.WriteLine($"Unknown command: {args[0]}. Use dotnet wivaryn --help.");
            return 1;
        }

        MacAppBundle? macAppBundle = null;
        if (OperatingSystem.IsMacOS() && args[0] == "build" &&
            !MacAppBundle.HasExplicitNonMacOSRuntime(args))
        {
            try
            {
                macAppBundle = MacAppBundle.Create(args, Environment.CurrentDirectory);
                macAppBundle.UseTemporaryPublishDirectory(startInfo);
            }
            catch (Exception error) when (error is ArgumentException or IOException or InvalidOperationException or
                                           System.Text.Json.JsonException or System.Xml.XmlException or
                                           UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Could not prepare the macOS app bundle: {error.Message}");
                return 1;
            }
        }

        bool enableDeveloperTools = args[0] == "build" && args.Skip(1).Any(IsDeveloperToolsOption);
        if (OperatingSystem.IsMacOS() && (args[0] == "dev" || enableDeveloperTools))
        {
            string? error = ConfigureMacDeveloperTools(startInfo, AppContext.BaseDirectory,
                RuntimeInformation.ProcessArchitecture, enableDeveloperTools);
            if (error is not null)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }
        if (OperatingSystem.IsMacOS() && enableDeveloperTools)
            Console.Error.WriteLine("Warning: macOS builds with -devtools use private WebKit APIs and are not suitable for the Mac App Store.");

        try
        {
            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Failed to start dotnet.");
            process.WaitForExit();
            if (process.ExitCode != 0)
                return process.ExitCode;

            if (macAppBundle is null)
                return 0;

            try
            {
                if (!OperatingSystem.IsMacOS())
                    throw new InvalidOperationException("A macOS app bundle can only be created on macOS.");
                macAppBundle.CreateBundle();
                return 0;
            }
            catch (Exception error) when (error is ArgumentException or IOException or InvalidOperationException or
                                           UnauthorizedAccessException or Win32Exception or FormatException or
                                           OverflowException)
            {
                Console.Error.WriteLine($"Could not create the macOS app bundle: {error.Message}");
                return 1;
            }
        }
        catch (Win32Exception error)
        {
            Console.Error.WriteLine($"Could not start dotnet: {error.Message}");
            return 1;
        }
        finally
        {
            macAppBundle?.CleanupPublishDirectory();
        }
    }

    internal static ProcessStartInfo? CreateStartInfo(string[] args)
    {
        if (args.Length == 0 || args[0] is not ("dev" or "build"))
            return null;

        bool enableDeveloperTools = args[0] == "build" && args.Skip(1).Any(IsDeveloperToolsOption);
        var startInfo = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        startInfo.Environment.Remove("WIVARYN_MACOS_DEVTOOLS_LIBRARY");
        if (args[0] == "dev")
        {
            startInfo.ArgumentList.Add("watch");
            startInfo.ArgumentList.Add("run");
            if (OperatingSystem.IsLinux())
                ConfigureLinuxDevelopmentEnvironment(startInfo);
        }
        else
        {
            startInfo.ArgumentList.Add("publish");
        }

        string[] forwardedArguments = args[1..];
        if (args[0] == "build" &&
            !forwardedArguments.Any(argument =>
                argument is "-c" or "--configuration" || argument.StartsWith("--configuration=", StringComparison.Ordinal)))
        {
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add("Release");
        }

        foreach (string argument in forwardedArguments)
        {
            if (args[0] == "build" && IsDeveloperToolsOption(argument))
                continue;
            startInfo.ArgumentList.Add(argument);
        }

        if (enableDeveloperTools)
            startInfo.ArgumentList.Add("-p:WivarynEnableDeveloperTools=true");

        return startInfo;
    }

    private static bool IsDeveloperToolsOption(string argument) =>
        string.Equals(argument, "-devtools", StringComparison.OrdinalIgnoreCase);

    internal static void ConfigureLinuxDevelopmentEnvironment(ProcessStartInfo startInfo)
    {
        string[] variables = ["GTK_PATH", "GTK_EXE_PREFIX", "GTK_IM_MODULE_FILE", "GIO_MODULE_DIR"];
        foreach (string variable in variables)
        {
            // Snap VS Code records the environment from before its GTK/GIO overrides.
            if (!startInfo.Environment.TryGetValue(variable + "_VSCODE_SNAP_ORIG", out string? original))
                continue;

            if (string.IsNullOrEmpty(original))
                startInfo.Environment.Remove(variable);
            else
                startInfo.Environment[variable] = original;
        }
    }

    internal static string? ConfigureMacDeveloperTools(ProcessStartInfo startInfo, string baseDirectory,
        Architecture architecture, bool forBuild = false)
    {
        if (forBuild)
        {
            string nativeDirectory = Path.Combine(baseDirectory, "native");
            if (!Directory.Exists(nativeDirectory))
                return $"The macOS developer inspector directory is missing: {nativeDirectory}";

            startInfo.ArgumentList.Add($"-p:WivarynMacDeveloperToolsDirectory={nativeDirectory}");
            return null;
        }

        string? rid = architecture switch
        {
            Architecture.X64 => "osx-x64",
            Architecture.Arm64 => "osx-arm64",
            _ => null
        };
        if (rid is null)
            return $"The macOS development inspector does not support architecture {architecture}.";

        string path = Path.Combine(baseDirectory, "native", rid, "libwivaryn_macos_devtools.dylib");
        if (!File.Exists(path))
            return $"The macOS development inspector is missing: {path}";

        startInfo.Environment["WIVARYN_MACOS_DEVTOOLS_LIBRARY"] = path;
        return null;
    }
}
