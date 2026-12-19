<div class="home-hero" markdown>
<div class="hero-copy" markdown>

<span class="hero-eyebrow">.NET × WEB × DESKTOP</span>

# 用 Web 技术，构建桌面应用

Wivaryn 使用系统 WebView，将 HTML、CSS 和 JavaScript 带入原生桌面窗口。通过 .NET 连接系统能力，轻松构建跨平台应用。

[开始使用](getting-started.md){ .md-button .md-button--primary }
[查看 GitHub](https://github.com/wivaryn-apps/wivaryn){ .md-button }

代码托管：[GitHub](https://github.com/wivaryn-apps/wivaryn) · [AtomGit](https://atomgit.com/wivaryn-apps/wivaryn) · [Gitee](https://gitee.com/wivaryn-apps/wivaryn)

相关项目：[WPFDevelopers（Windows 客户端开发）](https://github.com/WPFDevelopersOrg/WPFDevelopers) · [WPFDevelopers.Avalonia（跨平台原生开发）](https://github.com/WPFDevelopersOrg/WPFDevelopers.Avalonia)

</div>
<div class="hero-logo">
  <img src="images/logo.png" alt="Wivaryn Logo" width="220" height="220">
</div>
</div>

## 按目标查阅

<div class="grid cards" markdown>

- **从零开始**

    ---

    安装模板、准备运行环境，创建第一个 Wivaryn 应用。

    [阅读快速开始 →](getting-started.md)

- **窗口与通信**

    ---

    加载网页、配置窗口，了解 C# 与 JavaScript 如何交互。

    [了解浏览器窗口 →](browser.md)

- **窗口大小与自定义标题栏**

    ---

    设置窗口初始大小，了解 Windows 窗口控制与自定义标题栏。

    [查看窗口指南 →](window.md)

- **本地 Web 应用**

    ---

    将前端资源嵌入应用，通过类型化命令安全地调用 C#。

    [了解本地应用 →](local-app.md)

- **构建与分发**

    ---

    使用系统托盘，了解 NativeAOT 发布、平台依赖与排错。

    [查看发布指南 →](deployment.md)

</div>

## 系统 WebView

| 操作系统 | 使用的 WebView | 当前注意事项 |
|---|---|---|
| Windows | Microsoft Edge WebView2 | 目标机器必须有 WebView2 Runtime；若未安装，可从[微软下载页](https://developer.microsoft.com/microsoft-edge/webview2/)下载并安装 |
| macOS | WKWebView | 使用系统提供的 WebView，无需额外安装 |
| Linux | WebKitGTK 4.1 | 需要安装 WebKitGTK 4.1；托盘功能还需要 AppIndicator |

> **平台验证状态：** Windows、macOS 和 Linux 均已经过运行验证。CI 构建 Windows x64、macOS x64/arm64 和 Linux x64/arm64 原生桥接资产；构建成功并不代表所有系统版本、桌面环境和打包组合均已验证，分发前请在目标环境中验证。

## 示例代码

仓库的 [samples](https://github.com/wivaryn-apps/wivaryn/tree/main/samples) 目录包含可运行示例，另有 [模板项目](https://github.com/wivaryn-apps/wivaryn/tree/main/templates/wivaryn)：

| 示例 | 适合了解 |
|---|---|
| [OnlineDocs](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/OnlineDocs/Program.cs) | 在窗口中加载在线文档和本地加载提示 |
| [Standalone](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/Standalone/Program.cs) | 独立 WebView、HTML、音视频及双向消息 |
| [TrayDemo](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/TrayDemo/Program.cs) | 系统托盘、菜单及托盘生命周期 |
| [NativeMessageBoxDemo](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/NativeMessageBoxDemo/Program.cs) | 原生警告框、各平台图标及系统托盘 |
| [WivarynTemplate](https://github.com/wivaryn-apps/wivaryn/blob/main/templates/wivaryn/WivarynTemplate.csproj) | 模板项目、嵌入式网页及 Logo |
| [CustomWindow](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/CustomWindow/Program.cs) | Windows 自定义标题栏和窗口管理 |

## 界面展示

<div class="grid cards screenshot-gallery" markdown>

- **模板应用 · macOS**

    ![macOS 上的 Wivaryn 模板应用](images/macos.png)

    模板应用在 macOS 中的运行画面。

- **模板应用 · Linux**

    ![Linux 桌面中的 Wivaryn 模板应用](images/Linux.png)

    模板应用在 Linux 桌面中的运行画面。

- **OnlineDocs · Windows**

    ![OnlineDocs 示例在窗口中显示在线文档](images/OnlineWebpage.png)

    在原生窗口中浏览在线 Wivaryn 使用文档。

- **Standalone**

    ![Standalone 示例的音视频播放界面](images/Standalone.png)

    独立 WebView 的音视频播放示例。

- **TrayDemo**

    ![TrayDemo 示例的窗口与系统托盘菜单](images/TrayDemo.png)

    原生窗口与系统托盘菜单。

- **CustomWindow · Windows**

    ![CustomWindow 示例的自定义窗口界面](images/CustomWindow.png)

    自定义标题栏和桌面客户端界面，仅作界面演示。

</div>

## 基于 Wivaryn 的应用

[DeepSeek Harness GUI](https://github.com/yanjinhuagood/deepseek-harness-gui) 是使用 Wivaryn 和系统 WebView2 的非官方 Windows 桌面客户端。

<div class="grid cards screenshot-gallery" markdown>

- **Windows 运行效果**

    ![DeepSeek Harness GUI Windows 运行效果](https://raw.githubusercontent.com/yanjinhuagood/deepseek-harness-gui/main/screenshots/win.png)

- **DeepSeek Harness 界面**

    ![DeepSeek Harness GUI 界面](https://raw.githubusercontent.com/yanjinhuagood/deepseek-harness-gui/main/screenshots/win-dsh.png)

</div>

## 相关链接

- [GitHub 仓库](https://github.com/wivaryn-apps/wivaryn)
- [AtomGit 仓库](https://atomgit.com/wivaryn-apps/wivaryn)
- [Gitee 仓库](https://gitee.com/wivaryn-apps/wivaryn)
- [NuGet 包](https://www.nuget.org/packages/Wivaryn)
- [README 快速介绍](https://github.com/wivaryn-apps/wivaryn#readme)
