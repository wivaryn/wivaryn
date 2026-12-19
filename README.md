<div align="center">
  <img src="https://raw.githubusercontent.com/wivaryn-apps/wivaryn/main/Logo.png" alt="Wivaryn logo" width="160">
  <h1><a href="https://wivaryn-apps.github.io/wivaryn/">Wivaryn</a></h1>
</div>

[![NuGet downloads](https://img.shields.io/nuget/dt/wivaryn?label=NuGet%20downloads)](https://www.nuget.org/packages/wivaryn)

`Wivaryn` 是面向 .NET 8、9、10、11 的跨平台 Web 桌面应用框架。它使用系统自带的 WebView，在原生窗口中运行 HTML、CSS 和 JavaScript，并提供托盘图标以及 C# 与网页之间的消息通信。

项目地址：[GitHub](https://github.com/wivaryn-apps/wivaryn) · [AtomGit](https://atomgit.com/wivaryn-apps/wivaryn) · [Gitee](https://gitee.com/wivaryn-apps/wivaryn)

相关项目：[WPFDevelopers（Windows 客户端开发）](https://github.com/WPFDevelopersOrg/WPFDevelopers) · [WPFDevelopers.Avalonia（跨平台原生开发）](https://github.com/WPFDevelopersOrg/WPFDevelopers.Avalonia)

详细使用教程：[Wivaryn 文档](https://wivaryn-apps.github.io/wivaryn/)

| 平台 | WebView |
|---|---|
| Windows | WebView2 |
| macOS | WKWebView |
| Linux | WebKitGTK 4.1 |

## 安装模板

根据 `dotnet --version` 显示的 SDK 版本，选择以下命令安装最新模板（包含预览版）：

```bash
# .NET SDK 8 或 9
dotnet new install 'Wivaryn::*-*'

# .NET SDK 10 或 11
dotnet new install 'Wivaryn@*-*'
```

SDK 9.0.200 及以上也支持 `@`，可使用后一条命令避免 `::` 弃用提示。

Windows、Linux 和 macOS 上均可使用以下命令创建项目：

```sh
dotnet new wivaryn -n MyWivarynApp -o MyWivarynApp
```

`-n` 用于指定生成的项目名称，`-o` 用于指定输出目录；请将 `MyWivarynApp` 替换为自己的项目名称。

`MyWivarynApp` 和 `./MyWivarynApp` 都表示当前目录下的普通目录。bash/zsh 中不要使用未加引号的 `.\MyWivarynApp`，否则可能创建隐藏目录 `.MyWivarynApp`；可用 `ls -a` 查看。

已有项目可以在项目目录中添加或更新到最新兼容版本（包含预览版）：

```powershell
dotnet add package Wivaryn --prerelease
```

该命令会将选中的版本写入项目文件；后续更新需要重新运行命令。

模板默认目标框架为 .NET 8。在 Windows、Linux 和 macOS 上，都可以用 `--framework` 选择 .NET 9、10 或 11；请先安装相应版本的 .NET SDK：

```sh
dotnet new wivaryn -n MyWivarynApp -o MyWivarynApp --framework net9.0
dotnet new wivaryn -n MyWivarynApp -o MyWivarynApp --framework net10.0
dotnet new wivaryn -n MyWivarynApp -o MyWivarynApp --framework net11.0
```

进入项目目录：

```sh
cd MyWivarynApp
```

开发时运行热重载：

```sh
dotnet wivaryn dev
```

发布 NativeAOT 单文件：

```sh
dotnet wivaryn build
```

`dotnet build` 是常规编译，不会生成单文件。模板已启用 NativeAOT；安装 [Wivaryn CLI](docs/getting-started.md#command-line-tools) 后，在项目目录运行 `dotnet wivaryn build` 即可发布当前系统和架构的版本，无需指定 `-r` 或 `-o`。当前系统和架构由构建机决定：例如在 Linux x64 上直接运行该命令就会发布 Linux x64 版本。`-r` 用于显式指定目标 RID，`-o` 用于自定义输出目录；macOS 输出为 `publish/<项目名>.app`，其他平台输出可执行文件。跨系统或架构发布受 NativeAOT 支持范围和本机工具链限制，建议在对应目标系统上构建。

编译当前环境可用的版本：

```sh
dotnet wivaryn build
```

在 Windows x64 上，只需自定义输出目录时，**无需指定 `-r`**：

```powershell
dotnet wivaryn build -o .\publish
```

在 Linux 或 macOS 上也一样，**无需指定 `-r`**；CLI 会自动选择当前系统和架构：

```bash
dotnet wivaryn build -o ./publish
```

只有需要显式指定不同的目标系统或架构时，才使用 `-r <RID>`；跨系统或架构发布受 NativeAOT 支持范围和本机工具链限制。

未安装 CLI 时，也可在项目目录运行 `dotnet publish -c Release -r <RID> -o <输出目录>`。

Windows 目标机必须有 Microsoft Edge WebView2 Runtime；macOS 使用系统自带的 WKWebView，无需额外安装；Linux 运行前需安装 WebKitGTK 4.1，使用系统托盘时还需要 AppIndicator 运行时。

Ubuntu 上若出现 `/snap/core20/.../libpthread.so.0` 与 `GLIBC_PRIVATE` 错误，说明 WebKit 子进程加载了不兼容的 Snap 库；虚拟机中还可能出现 DRI2/DRI3 渲染警告。处理步骤见[Linux / Ubuntu 启动排障](docs/getting-started.md#linux-ubuntu-startup)。

## 命令行工具

创建项目时，确认安装 Wivaryn CLI。安装后，在项目目录运行 `dotnet wivaryn dev` 启动开发，或运行 `dotnet wivaryn build` 发布应用。Visual Studio 用户也可以直接按 F5 运行，不需要安装 CLI。手动安装和更新方法见[快速开始](docs/getting-started.md#command-line-tools)。

```powershell
dotnet wivaryn dev
dotnet wivaryn build
```

`dev` 调用 `dotnet watch run`；`build` 调用 `dotnet publish -c Release`，并默认使用模板项目配置的当前平台 RID，生成 NativeAOT 单文件。可显式传入 `-r` 选择目标 RID 和 `-o` 指定输出目录。macOS 上，`build` 会自动将发布结果打包为 `.app`，并从 `wivaryn.json` 的 `macIcon`（或 `icon`）生成 Finder 图标；默认模板已配置好示例图标。部署到 Test、UAT 或 Prod 环境时使用 `build`。新模板的 Debug 构建默认启用开发者工具，Release 默认关闭；需要时可用 `dotnet wivaryn build -devtools` 显式启用。该 macOS 构建包含使用 WebKit 私有 API 的快捷键 helper，不适用于 Mac App Store。工具需要 .NET 8 运行时以及与项目匹配的 .NET SDK。

跨平台原生消息框由 `NativeMessageBox` 提供。浏览器后端无法初始化时，框架会自动显示错误提示；Linux 桌面提示依赖 `zenity` 或 `kdialog`，无可用图形提示工具时错误会写入标准错误输出。

```csharp
NativeMessageBox.Show(
    "操作无法完成。",
    "提示",
    NativeMessageBoxIcon.Warning);
```

需要让消息框归属于主窗口时，在窗口创建线程传入独立的 `BrowserView`：

```csharp
NativeMessageBox.Show(browser, "操作无法完成。", "提示", NativeMessageBoxIcon.Warning);
```

此重载使用原生窗口模态提示（macOS 为窗口 sheet），需要更新后的原生桥接库；无 owner 的重载仍可在浏览器启动失败时使用。Linux 的有 owner 消息框使用 GTK，无需 `zenity` 或 `kdialog`。

## 外部链接

默认情况下，点击 HTTP/HTTPS 链接会交给系统默认浏览器打开。若希望在当前 WebView 中打开，可将 `BrowserOptions.OpenExternalLinksInBrowser` 设为 `false`：

```csharp
using var browser = new BrowserView(new BrowserOptions
{
    Title = "My app",
    OpenExternalLinksInBrowser = false,
    EnableDefaultContextMenu = false
});
```

此选项只处理用户点击的 HTTP/HTTPS 链接，不会影响应用主动调用 `Navigate` 的导航。通过 `LoadApplication` 加载的本地应用仍遵守其导航策略，不会因该选项放开外部导航。

## 示例

示例源码位于 [`samples`](https://github.com/wivaryn-apps/wivaryn/tree/main/samples)，模板项目位于 [`templates/wivaryn`](https://github.com/wivaryn-apps/wivaryn/tree/main/templates/wivaryn)：

仓库示例和新模板的 Debug 构建默认启用开发者工具。Windows 可按 `F12` 或 `Ctrl+Shift+I`；Linux 可按 `Ctrl+Shift+I`；macOS 13.3 或更高版本可使用 Safari 的“开发”菜单，`dev` 和 `build -devtools` 中还可按 `Command+Option+I`。macOS 快捷键使用私有 API；启用 `-devtools` 的 macOS 构建不适用于 Mac App Store。详细步骤见[开发者工具文档](https://wivaryn-apps.github.io/wivaryn/browser/#developer-tools)。

| 示例 | 内容 |
|---|---|
| [OnlineDocs](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/OnlineDocs/Program.cs) | 在原生窗口中加载在线 Wivaryn 使用文档 |
| [Standalone](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/Standalone/Program.cs) | Web 页面、音视频及 C# / JavaScript 消息通信 |
| [TrayDemo](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/TrayDemo/Program.cs) | Web 窗口、系统托盘、菜单和事件（关闭窗口后可从托盘菜单退出） |
| [NativeMessageBoxDemo](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/NativeMessageBoxDemo/Program.cs) | 原生警告框、应用图标和系统托盘 |
| [WivarynTemplate](https://github.com/wivaryn-apps/wivaryn/blob/main/templates/wivaryn/WivarynTemplate.csproj) | 模板项目，展示嵌入的网页和 Logo |
| [CustomWindow](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/CustomWindow/Program.cs) | 自定义标题栏、窗口控制及桌面客户端界面（Windows，仅界面演示） |

### 界面截图

**模板应用 · macOS**

![macOS 上的 Wivaryn 模板应用](https://raw.githubusercontent.com/wivaryn-apps/wivaryn/main/docs/images/macos.png)

**模板应用 · Linux**

![Linux 上的 Wivaryn 模板应用](https://raw.githubusercontent.com/wivaryn-apps/wivaryn/main/docs/images/Linux.png)

**OnlineDocs · Windows**

![OnlineDocs 在窗口中显示在线文档](https://raw.githubusercontent.com/wivaryn-apps/wivaryn/main/docs/images/OnlineWebpage.png)

**Standalone**

![Standalone 示例截图](https://raw.githubusercontent.com/wivaryn-apps/wivaryn/main/docs/images/Standalone.png)

**TrayDemo**

![TrayDemo 示例截图](https://raw.githubusercontent.com/wivaryn-apps/wivaryn/main/docs/images/TrayDemo.png)

**NativeMessageBoxDemo**

![Ubuntu 上的原生消息框](https://raw.githubusercontent.com/wivaryn-apps/wivaryn/main/docs/images/ubuntu-MessageBox.png)

![Ubuntu 上的 NativeMessageBoxDemo 托盘图标](https://raw.githubusercontent.com/wivaryn-apps/wivaryn/main/docs/images/ubuntu-TrayIcon.png)

![macOS 上的 NativeMessageBoxDemo 托盘图标](https://raw.githubusercontent.com/wivaryn-apps/wivaryn/main/docs/images/MacOS-TrayIcon.png)

**CustomWindow**

![CustomWindow 示例截图](https://raw.githubusercontent.com/wivaryn-apps/wivaryn/main/docs/images/CustomWindow.png)

除 `NativeMessageBoxDemo` 外，示例项目通过 NuGet 包 `Wivaryn` 引用库及原生桥接资产，仓库内的版本由 `Directory.Build.props` 统一指定。新包发布后，不需要先在仓库中构建桥接库；版本尚未发布时，需要配置包含该版本的本地包源。`NativeMessageBoxDemo` 引用本地源码：Linux 上运行时会自动构建最新的原生桥接库；Windows 和 macOS 需先构建桥接库，Windows 可运行 `.\scripts\build-native.ps1`。

Linux 自动构建需要 CMake、C++ 编译器、pkg-config 和 WebKitGTK/AppIndicator 开发包。Ubuntu/Debian 可安装：

```bash
sudo apt install cmake g++ pkg-config libwebkit2gtk-4.1-dev libgtk-3-dev libayatana-appindicator3-dev
```

虚拟机中的 DRI/EGL 警告与原生消息框无关。

然后运行示例：

```powershell
dotnet run --project .\samples\OnlineDocs\OnlineDocs.csproj
dotnet run --project .\samples\Standalone\Standalone.csproj
dotnet run --project .\samples\TrayDemo\TrayDemo.csproj
dotnet run --project .\samples\NativeMessageBoxDemo\NativeMessageBoxDemo.csproj
dotnet run --project .\templates\wivaryn\WivarynTemplate.csproj
dotnet run --project .\samples\CustomWindow\CustomWindow.csproj
```

Linux/macOS 可运行跨平台的 `OnlineDocs`、`Standalone`、`TrayDemo`、`NativeMessageBoxDemo` 示例和模板项目：

```bash
dotnet run --project ./samples/OnlineDocs/OnlineDocs.csproj
dotnet run --project ./samples/Standalone/Standalone.csproj
dotnet run --project ./samples/TrayDemo/TrayDemo.csproj
dotnet run --project ./samples/NativeMessageBoxDemo/NativeMessageBoxDemo.csproj
dotnet run --project ./templates/wivaryn/WivarynTemplate.csproj
```

`NativeMessageBoxDemo` 使用通用 `icon` 配置 Linux 窗口图标和 macOS Dock 图标，并用 `winIcon` 指定 Windows 所需的 `.ico` 文件；托盘菜单可显示窗体或退出程序，关闭窗口也会退出。Windows 托盘菜单默认使用浅色现代风格。Linux Wayland 程序坞图标还需要已安装且匹配应用 ID 的 `.desktop` 条目。在 macOS 中，先构建当前架构的原生桥接库，再用 CLI 自动打包带 Finder 图标的 `.app`：

```bash
case "$(uname -m)" in
  arm64) rid=osx-arm64 ;;
  x86_64) rid=osx-x64 ;;
  *) echo "Unsupported architecture" >&2; exit 1 ;;
esac
cmake -S native -B "artifacts/build/$rid" -DCMAKE_BUILD_TYPE=Release \
  "-DWB_OUTPUT_DIR=$PWD/artifacts/native/$rid"
cmake --build "artifacts/build/$rid" --config Release
dotnet wivaryn build ./samples/NativeMessageBoxDemo/NativeMessageBoxDemo.csproj \
  -o ./output/NativeMessageBoxDemo/macos
open ./output/NativeMessageBoxDemo/macos/NativeMessageBoxDemo.app
```

发布分发前仍需根据需要进行签名和公证。

Windows 目标机必须有 Microsoft Edge WebView2 Runtime；若未安装，请从[微软 WebView2 下载页](https://developer.microsoft.com/microsoft-edge/webview2/)下载并安装。Windows、macOS 和 Linux 均已经过运行验证。GitHub Actions 会构建 Windows x64、macOS x64/arm64 和 Linux x64/arm64 原生桥接库，并检查 NuGet 包中的平台资产；其中 macOS 使用 macOS 15 构建，Linux 使用 Ubuntu 24.04 构建。这些构建环境并非兼容系统版本的完整列表，分发前仍应在目标系统上验证。

## 基于 Wivaryn 的应用

[DeepSeek Harness GUI](https://github.com/yanjinhuagood/deepseek-harness-gui) 是使用 Wivaryn 和系统 WebView2 的非官方 Windows 桌面客户端。

![DeepSeek Harness GUI Windows 运行效果](https://raw.githubusercontent.com/yanjinhuagood/deepseek-harness-gui/main/screenshots/win.png)

![DeepSeek Harness GUI 界面](https://raw.githubusercontent.com/yanjinhuagood/deepseek-harness-gui/main/screenshots/win-dsh.png)
