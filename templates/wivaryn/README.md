# Wivaryn 应用

这是一个使用 Wivaryn 在原生窗口中运行 Web 内容的 .NET 应用模板。

## 项目地址

- [GitHub](https://github.com/wivaryn-apps/wivaryn)
- [AtomGit](https://atomgit.com/wivaryn-apps/wivaryn)
- [Gitee](https://gitee.com/wivaryn-apps/wivaryn)

## 运行

```powershell
dotnet run
```

窗口标题、尺寸和常用选项可直接在项目根目录的 `wivaryn.json` 中修改；应用启动时会加载该文件并转换为 `BrowserOptions`。模板自带单独的品牌图片 `logo.png` 和圆角白底应用图标 `app-icon.png` / `app-icon.ico`：通用 `icon` 用于 Linux 和 macOS，Windows 用 `winIcon` 指定 ICO 窗口图标；需要平台专属图标时可分别配置 `linuxIcon` 或 `macIcon`。

| JSON 属性 | 默认值 | 含义 |
|---|---|---|
| `title` | `"Wivaryn"` | 原生窗口标题。 |
| `width` | `1024` | 窗口创建时的初始宽度，必须为正数。 |
| `height` | `768` | 窗口创建时的初始高度，必须为正数。 |
| `enableDeveloperTools` | `false` | 是否启用 WebView 开发者工具；Debug 模板和 `build -devtools` 会额外启用。 |
| `enableDefaultContextMenu` | `true` | 是否启用平台默认右键菜单。 |
| `openExternalLinksInBrowser` | `true` | 用户点击 HTTP/HTTPS 链接时是否交给系统默认浏览器打开。 |
| `useCustomTitleBar` | `false` | 是否在 Windows 独立窗口中启用网页自绘标题栏。 |

创建项目时确认安装工具，即可获取最新的项目本地 CLI（包含预览版）；如未安装，请先在项目目录运行 `dotnet tool install Wivaryn.Cli --local --prerelease`。安装会把选中的版本写入工具清单，请将其提交到版本控制；其他开发者或 CI 执行 `dotnet tool restore` 即可恢复相同版本。已有项目使用 `dotnet tool update Wivaryn.Cli --local --prerelease` 主动升级，无需同步升级 Wivaryn 应用包。

安装后，在项目目录运行 `dotnet wivaryn dev` 启动开发，或运行 `dotnet wivaryn build` 发布应用。

CLI 以 .NET 8 为目标，未安装 .NET 8 时允许使用更高大版本运行时启动；应用本身仍需目标框架对应的 SDK 和运行时。默认模板目标为 `net8.0`，仅安装 .NET 11 时可在创建项目时指定 `--framework net11.0`。

`dotnet wivaryn dev` 监听并运行开发构建，不会自动检查或升级 CLI；`dotnet wivaryn build` 默认以 Release 配置发布当前系统和架构的 NativeAOT 单文件，无需额外参数。`-r` 用于显式指定目标 RID，`-o` 用于自定义输出目录；跨系统或架构发布受 NativeAOT 支持范围和本机工具链限制，建议在对应目标系统上构建。部署到 Test、UAT 或 Prod 环境使用 `build`。

## 发布单文件

安装 CLI 后，在项目目录运行 `dotnet wivaryn build` 即可发布当前系统和架构的版本。CLI 默认选择当前系统和架构；`-o` 用于自定义输出目录，只有需要指定不同目标时才使用 `-r <RID>`。以下示例需在对应目标系统上运行。在 Windows x64 上只需自定义输出目录时，**无需指定 `-r`**：

```powershell
dotnet wivaryn build -o .\publish
```

Linux 和 macOS 上也**无需指定 `-r`**：

```bash
dotnet wivaryn build -o ./publish
```

未安装 CLI 时，也可在项目目录运行 `dotnet publish -c Release -r <RID> -o <输出目录>`。

Windows 目标机必须安装 Microsoft Edge WebView2 Runtime；macOS 使用系统自带的 WKWebView，无需额外安装；Linux 运行前需要安装 WebKitGTK 4.1。详情见[部署文档](https://wivaryn-apps.github.io/wivaryn/deployment/)。

模板的 Debug 构建默认启用开发者工具，包括 Visual Studio F5 和默认的 `dotnet run`；Release 默认关闭，需要时可用 `dotnet wivaryn build -devtools` 显式开启。Windows 可按 F12 或 Ctrl+Shift+I，Linux 可按 Ctrl+Shift+I。macOS 13.3 或更高版本可通过 Safari 的“开发”菜单检查应用 WebView；使用 `dotnet wivaryn dev` 或 `dotnet wivaryn build -devtools` 时也可按 Command+Option+I。快捷键使用 CLI 自带的 WebKit 私有 API，因此启用该选项的 macOS 构建不适用于 Mac App Store；普通 Release 不含该开发库。更多信息见 [Wivaryn 文档](https://wivaryn-apps.github.io/wivaryn/browser/#developer-tools)。


模板 demo 将 `BrowserOptions.OpenExternalLinksInBrowser` 设为 `true`，因此点击页面中的[Wivaryn 使用文档](https://wivaryn-apps.github.io/wivaryn/)和项目链接会交给系统默认浏览器打开。
