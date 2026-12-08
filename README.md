<p align="center">
  <img src="Logo.png" alt="web-shell logo" width="160">
</p>

# web-shell

[![NuGet downloads](https://img.shields.io/nuget/dt/web-shell?label=NuGet%20downloads)](https://www.nuget.org/packages/web-shell)

`web-shell` 是面向 .NET 8、9、10、11 的跨平台 Web 应用框架。它使用系统自带的 WebView，在原生窗口中运行 HTML、CSS 和 JavaScript，并提供托盘图标以及 C# 与网页之间的消息通信。

项目地址：[GitHub](https://github.com/yanjinhuagood/web-shell) · [AtomGit](https://atomgit.com/yanjinhua/web-shell) · [Gitee](https://gitee.com/yanjinhua/web-shell)

| 平台 | WebView |
|---|---|
| Windows | WebView2 |
| macOS | WKWebView |
| Linux | WebKitGTK 4.1 |

## 安装模板

安装预览版模板并创建默认的 .NET 8 项目：

```powershell
dotnet new install web-shell::0.1.0-preview
dotnet new web-shell -n MyWebShellApp -o .\MyWebShellApp
```

模板默认目标框架为 .NET 8。要使用 .NET 9、10 或 11，创建时用 `--framework` 选择，并安装相应版本的 .NET SDK：

```powershell
dotnet new web-shell -n MyWebShellApp -o .\MyWebShellApp --framework net9.0
dotnet new web-shell -n MyWebShellApp -o .\MyWebShellApp --framework net10.0
dotnet new web-shell -n MyWebShellApp -o .\MyWebShellApp --framework net11.0
```

进入项目目录后，可直接运行或编译：

```powershell
cd .\MyWebShellApp
dotnet run -- --smoke-test
dotnet build -c Release
```

`build` 是常规编译，不会生成单文件。要发布 NativeAOT 单文件：

```powershell
dotnet publish .\MyWebShellApp.csproj -c Release -o .\publish
Get-ChildItem .\publish -File
Start-Process .\publish\MyWebShellApp.exe
```

Windows x64 的发布目录应只有一个 `MyWebShellApp.exe`；发布后双击运行即可打开 Web 应用。目标机仍需安装 Microsoft Edge WebView2 Runtime。

## 示例

示例源码位于 [`samples`](samples/)：

| 示例 | 内容 |
|---|---|
| [Standalone](samples/Standalone/Program.cs) | Web 页面、音视频及 C# / JavaScript 消息通信 |
| [TrayDemo](samples/TrayDemo/Program.cs) | 系统托盘、菜单和事件 |
| [LocalApp](samples/LocalApp/Program.cs) | 本地 Web 应用与类型化命令（Windows） |

示例项目通过 NuGet 包 `web-shell`（`0.1.0-preview`）引用库及原生桥接资产，不需要先在仓库中构建桥接库。

然后运行示例：

```powershell
dotnet run --project .\samples\Standalone\Standalone.csproj
dotnet run --project .\samples\TrayDemo\TrayDemo.csproj
dotnet run --project .\samples\LocalApp\LocalApp.csproj
```

Windows 需要安装 Microsoft Edge WebView2 Runtime。当前已验证 Windows x64；macOS 和 Linux 需要各自平台的原生桥接库及 WebView Runtime。
