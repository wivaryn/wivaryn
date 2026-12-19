# Wivaryn CLI

The Wivaryn CLI provides project-local commands for developing and publishing Wivaryn applications.

The CLI targets .NET 8 and can run on a newer major runtime when .NET 8 is not installed. Developing an application still requires the SDK and runtime appropriate for its target framework.

```sh
dotnet wivaryn dev
dotnet wivaryn build
dotnet wivaryn --version
```

- `dev` runs `dotnet watch run`.
- `build` produces a Release NativeAOT single-file application by running `dotnet publish`. The generated template defaults to the current SDK platform; pass `-r` to select a target RID or `-o` to choose the output directory. On macOS, the CLI packages the publish output as `<output>/<project>.app` and creates its Finder icon from `macIcon` (or `icon`) in `wivaryn.json`; the default template includes an icon.
- `--version` (or `-v`) displays the CLI and Wivaryn package versions.
- Add `-devtools` to `build` to enable the WebView inspector in that Release output. On macOS, this embeds a helper that uses private WebKit APIs; do not submit that build to the Mac App Store.

New projects install the latest CLI (including prereleases) with `dotnet tool install Wivaryn.Cli --local --prerelease` after confirmation. The selected version is saved in `.config/dotnet-tools.json`; commit that manifest so teammates and CI can restore the same version with `dotnet tool restore`. Upgrade existing projects explicitly with `dotnet tool update Wivaryn.Cli --local --prerelease`. CLI releases are independent of the Wivaryn application package, and `dev` does not check for updates.

macOS development builds include a separate inspector helper used by `Command+Option+I`. Release builds include it only when `-devtools` is specified; that option is not suitable for Mac App Store builds.

On Linux, `dev` restores `GTK_PATH`, `GTK_EXE_PREFIX`, `GTK_IM_MODULE_FILE`, and `GIO_MODULE_DIR` from their matching `_VSCODE_SNAP_ORIG` markers when launched from Snap VS Code. Empty originals are removed from the child environment, preventing the system WebKitGTK processes from loading Snap GTK/GIO modules. Unmarked variables, the parent terminal, and `build` are unchanged.

Documentation: https://wivaryn-apps.github.io/wivaryn/
