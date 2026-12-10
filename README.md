<img src="https://raw.githubusercontent.com/wivaryn/wivaryn/main/Logo.png" alt="Wivaryn logo" width="160">

# [Wivaryn](https://wivaryn.github.io/wivaryn/)

[![NuGet downloads](https://img.shields.io/nuget/dt/wivaryn?label=NuGet%20downloads)](https://www.nuget.org/packages/wivaryn)

`Wivaryn` 是面向 .NET 8、9、10、11 的跨平台 Web 桌面应用框架。它使用系统自带的 WebView，在原生窗口中运行 HTML、CSS 和 JavaScript，并提供托盘图标以及 C# 与网页之间的消息通信。

项目地址：[GitHub](https://github.com/wivaryn/wivaryn) · [AtomGit](https://atomgit.com/wivaryn/wivaryn) · [Gitee](https://gitee.com/wivaryn/wivaryn)

详细使用教程：[Wivaryn 文档](https://wivaryn.github.io/wivaryn/)

本地预览文档需要 Python：

```powershell
python -m pip install -r requirements-docs.txt
python -m mkdocs serve
```

然后打开 `http://127.0.0.1:8000/`。保存 Markdown 文件后，浏览器会自动刷新。

macOS/Linux：

```bash
python3 -m pip install -r requirements-docs.txt
python3 -m mkdocs serve
```

| 平台 | WebView |
|---|---|
| Windows | WebView2 |
| macOS | WKWebView |
| Linux | WebKitGTK 4.1 |

## 安装模板

安装最新模板（包含预览版）并创建默认的 .NET 8 项目：

```powershell
dotnet new install 'Wivaryn::*-*'
dotnet new wivaryn -n MyWivarynApp -o .\MyWivarynApp
```

Linux 和 macOS 使用 bash/zsh 时，命令如下：

```bash
dotnet new install 'Wivaryn::*-*'
dotnet new wivaryn -n MyWivarynApp -o ./MyWivarynApp
```

已有项目可以在项目目录中添加或更新到最新兼容版本（包含预览版）：

```powershell
dotnet add package Wivaryn --prerelease
```

该命令会将选中的版本写入项目文件；后续更新需要重新运行命令。

模板默认目标框架为 .NET 8。要使用 .NET 9、10 或 11，创建时用 `--framework` 选择，并安装相应版本的 .NET SDK：

```powershell
dotnet new wivaryn -n MyWivarynApp -o .\MyWivarynApp --framework net9.0
dotnet new wivaryn -n MyWivarynApp -o .\MyWivarynApp --framework net10.0
dotnet new wivaryn -n MyWivarynApp -o .\MyWivarynApp --framework net11.0
```

Linux/macOS 下同样可以使用 `--framework`，例如：

```bash
dotnet new wivaryn -n MyWivarynApp -o ./MyWivarynApp --framework net9.0
dotnet new wivaryn -n MyWivarynApp -o ./MyWivarynApp --framework net10.0
dotnet new wivaryn -n MyWivarynApp -o ./MyWivarynApp --framework net11.0
```

进入项目目录后，可直接运行或编译：

```powershell
cd .\MyWivarynApp
dotnet run -- --smoke-test
dotnet build -c Release
```

Linux/macOS 下：

```bash
cd ./MyWivarynApp
dotnet run -- --smoke-test
dotnet build -c Release
```

`build` 是常规编译，不会生成单文件。要发布 NativeAOT 单文件：

```powershell
dotnet publish .\MyWivarynApp.csproj -c Release -o .\publish
Get-ChildItem .\publish -File
Start-Process .\publish\MyWivarynApp.exe
```

Windows x64 的发布目录应只有一个 `MyWivarynApp.exe`；发布后双击运行即可打开 Web 应用。目标机必须有 Microsoft Edge WebView2 Runtime；若未安装，请从[微软 WebView2 下载页](https://developer.microsoft.com/microsoft-edge/webview2/)下载并安装。

在 Linux/macOS 上，指定目标 RID 发布并运行生成的可执行文件。请按目标机器选择 RID；macOS 支持 `osx-arm64`（Apple Silicon）和 `osx-x64`（Intel）。

```bash
# Linux x64
dotnet publish ./MyWivarynApp.csproj -c Release -r linux-x64 -o ./publish
./publish/MyWivarynApp

# macOS Apple Silicon
dotnet publish ./MyWivarynApp.csproj -c Release -r osx-arm64 -o ./publish
./publish/MyWivarynApp
```

Linux ARM64 用户将 `linux-x64` 替换为 `linux-arm64`，macOS Intel 用户将 `osx-arm64` 替换为 `osx-x64`。macOS 使用系统自带的 WKWebView，无需额外安装；Linux 运行前需安装 WebKitGTK 4.1，使用系统托盘时还需要 AppIndicator 运行时。

## 外部链接

默认情况下，点击 HTTP/HTTPS 链接会交给系统默认浏览器打开。若希望在当前 WebView 中打开，可将 `BrowserOptions.OpenExternalLinksInBrowser` 设为 `false`：

```csharp
using var browser = new BrowserView(new BrowserOptions
{
    Title = "My app",
    OpenExternalLinksInBrowser = false
});
```

此选项只处理用户点击的 HTTP/HTTPS 链接，不会影响应用主动调用 `Navigate` 的导航。通过 `LoadApplication` 加载的本地应用仍遵守其导航策略，不会因该选项放开外部导航。

## 示例

示例源码位于 [`samples`](https://github.com/wivaryn/wivaryn/tree/main/samples)，模板项目位于 [`templates/wivaryn`](https://github.com/wivaryn/wivaryn/tree/main/templates/wivaryn)：

| 示例 | 内容 |
|---|---|
| [Standalone](https://github.com/wivaryn/wivaryn/blob/main/samples/Standalone/Program.cs) | Web 页面、音视频及 C# / JavaScript 消息通信 |
| [TrayDemo](https://github.com/wivaryn/wivaryn/blob/main/samples/TrayDemo/Program.cs) | Web 窗口、系统托盘、菜单和事件（关闭窗口后可从托盘菜单退出） |
| [WivarynDemo](https://github.com/wivaryn/wivaryn/blob/main/templates/wivaryn/WivarynDemo.csproj) | 模板项目，展示嵌入的网页和 Logo |
| [CustomWindow](https://github.com/wivaryn/wivaryn/blob/main/samples/CustomWindow/Program.cs) | 自定义标题栏、窗口控制及桌面客户端界面（Windows，仅界面演示） |

### 界面截图

**模板应用 · macOS**

![macOS 上的 Wivaryn 模板应用](https://raw.githubusercontent.com/wivaryn/wivaryn/main/docs/images/macos.png)

**Standalone**

![Standalone 示例截图](https://raw.githubusercontent.com/wivaryn/wivaryn/main/docs/images/Standalone.png)

**TrayDemo**

![TrayDemo 示例截图](https://raw.githubusercontent.com/wivaryn/wivaryn/main/docs/images/TrayDemo.png)

**CustomWindow**

![CustomWindow 示例截图](https://raw.githubusercontent.com/wivaryn/wivaryn/main/docs/images/CustomWindow.png)

示例项目通过 NuGet 包 `Wivaryn` 引用库及原生桥接资产，具体版本以项目文件为准。新包发布后，不需要先在仓库中构建桥接库。

然后运行示例：

```powershell
dotnet run --project .\samples\Standalone\Standalone.csproj
dotnet run --project .\samples\TrayDemo\TrayDemo.csproj
dotnet run --project .\templates\wivaryn\WivarynDemo.csproj
dotnet run --project .\samples\CustomWindow\CustomWindow.csproj
```

Linux/macOS 可运行跨平台的 `Standalone`、`TrayDemo` 示例和模板项目：

```bash
dotnet run --project ./samples/Standalone/Standalone.csproj
dotnet run --project ./samples/TrayDemo/TrayDemo.csproj
dotnet run --project ./templates/wivaryn/WivarynDemo.csproj
```

Windows 目标机必须有 Microsoft Edge WebView2 Runtime；若未安装，请从[微软 WebView2 下载页](https://developer.microsoft.com/microsoft-edge/webview2/)下载并安装。GitHub Actions 会构建 Windows x64、macOS x64/arm64 和 Linux x64/arm64 原生桥接库，并检查 NuGet 包中的平台资产。当前只有 Windows x64 经过运行验证；macOS 使用系统自带的 WKWebView，Linux 需要 WebKitGTK 4.1，使用托盘时还需要 AppIndicator。
