<p align="center">
  <img src="https://raw.githubusercontent.com/wivaryn/wivaryn/main/Logo.png" alt="Wivaryn logo" width="160">
</p>

# Wivaryn

[![NuGet downloads](https://img.shields.io/nuget/dt/wivaryn?label=NuGet%20downloads)](https://www.nuget.org/packages/wivaryn)

`Wivaryn` 是面向 .NET 8、9、10、11 的跨平台 Web 桌面应用框架。它使用系统自带的 WebView，在原生窗口中运行 HTML、CSS 和 JavaScript，并提供托盘图标以及 C# 与网页之间的消息通信。

项目地址：[GitHub](https://github.com/wivaryn/wivaryn) · [AtomGit](https://atomgit.com/wivaryn/wivaryn) · [Gitee](https://gitee.com/wivaryn/wivaryn)

| 平台 | WebView |
|---|---|
| Windows | WebView2 |
| macOS | WKWebView |
| Linux | WebKitGTK 4.1 |

## 安装模板

安装预览版模板并创建默认的 .NET 8 项目：

```powershell
dotnet new install Wivaryn::0.1.0-preview
dotnet new wivaryn -n MyWivarynApp -o .\MyWivarynApp
```

模板默认目标框架为 .NET 8。要使用 .NET 9、10 或 11，创建时用 `--framework` 选择，并安装相应版本的 .NET SDK：

```powershell
dotnet new wivaryn -n MyWivarynApp -o .\MyWivarynApp --framework net9.0
dotnet new wivaryn -n MyWivarynApp -o .\MyWivarynApp --framework net10.0
dotnet new wivaryn -n MyWivarynApp -o .\MyWivarynApp --framework net11.0
```

进入项目目录后，可直接运行或编译：

```powershell
cd .\MyWivarynApp
dotnet run -- --smoke-test
dotnet build -c Release
```

`build` 是常规编译，不会生成单文件。要发布 NativeAOT 单文件：

```powershell
dotnet publish .\MyWivarynApp.csproj -c Release -o .\publish
Get-ChildItem .\publish -File
Start-Process .\publish\MyWivarynApp.exe
```

Windows x64 的发布目录应只有一个 `MyWivarynApp.exe`；发布后双击运行即可打开 Web 应用。目标机仍需安装 Microsoft Edge WebView2 Runtime。

## 示例

示例源码位于 [`samples`](https://github.com/wivaryn/wivaryn/tree/main/samples)：

| 示例 | 内容 |
|---|---|
| [Standalone](https://github.com/wivaryn/wivaryn/blob/main/samples/Standalone/Program.cs) | Web 页面、音视频及 C# / JavaScript 消息通信 |
| [TrayDemo](https://github.com/wivaryn/wivaryn/blob/main/samples/TrayDemo/Program.cs) | Web 窗口、系统托盘、菜单和事件（关闭窗口后可从托盘菜单退出） |
| [LocalApp](https://github.com/wivaryn/wivaryn/blob/main/samples/LocalApp/Program.cs) | 本地 Web 应用与类型化命令（Windows） |
| [CustomWindow](https://github.com/wivaryn/wivaryn/blob/main/samples/CustomWindow/Program.cs) | 自定义标题栏、窗口控制及桌面客户端界面（Windows，仅界面演示） |

### 界面截图

**Standalone**

![Standalone 示例截图](https://raw.githubusercontent.com/wivaryn/wivaryn/main/docs/images/Standalone.png)

**TrayDemo**

![TrayDemo 示例截图](https://raw.githubusercontent.com/wivaryn/wivaryn/main/docs/images/TrayDemo.png)

**CustomWindow**

![CustomWindow 示例截图](https://raw.githubusercontent.com/wivaryn/wivaryn/main/docs/images/CustomWindow.png)

示例项目通过 NuGet 包 `Wivaryn`（`0.1.0-preview`）引用库及原生桥接资产。新包发布后，不需要先在仓库中构建桥接库。

然后运行示例：

```powershell
dotnet run --project .\samples\Standalone\Standalone.csproj
dotnet run --project .\samples\TrayDemo\TrayDemo.csproj
dotnet run --project .\samples\LocalApp\LocalApp.csproj
dotnet run --project .\samples\CustomWindow\CustomWindow.csproj
```

Windows 需要安装 Microsoft Edge WebView2 Runtime。GitHub Actions 会构建 Windows x64、macOS x64/arm64 和 Linux x64 原生桥接库，并检查 NuGet 包中的平台资产。当前只有 Windows x64 经过运行验证；macOS 和 Linux 仍需各自平台的 WebView Runtime，Linux 还需 WebKitGTK 和 AppIndicator 运行时。
