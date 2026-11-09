# WPFDevelopers.WebBrowser

基于系统 WebView 的 .NET 浏览器宿主框架，通过 C# API、C ABI 和平台原生后端提供独立窗口与嵌入能力。**名称沿用当前项目，但 Core 不依赖 WPF、WinForms 或 Avalonia。**

运行时改造进度、使用契约及后续阶段，见 [运行时与改造路线](docs/runtime-roadmap.zh-CN.md)。项目保留自己的 C# API、C ABI 和平台后端，不引入其他 WebView 宿主框架。

## 分层

```text
控制台 / 其他原生宿主                Avalonia 应用
           |                            |
           |              WPFDevelopers.WebBrowser.Avalonia
           |                  (NativeControlHost)
           +----------------------------+
                         |
           WPFDevelopers.WebBrowser.Core
           (net8.0, LibraryImport, NativeAOT)
                         |
               原生桥接库 / C ABI
              /          |           \
        WebView2      WKWebView    WebKitGTK 4.1
        Windows        macOS       Linux / GTK3
```

Core 可单独通过项目引用或打包后的 NuGet 包使用；只有适配包引用 Avalonia。控制台示例默认开启 `PublishAot`，不会把整个 Avalonia 带入输出。

## 当前能力与边界

Linux 独立窗口新增 `SupportsWindowVisibility` 能力：`Show()`、`Hide()`、`Activate()` 和可取消的 `Closing` 事件，可配合 Ayatana `TrayIcon` 实现关闭隐藏与托盘恢复。需重新构建原生桥（特性位 16）；嵌入窗口不支持，其他窗口管理接口仍仅限 Windows。Linux 托盘要求桌面启用 AppIndicator/StatusNotifier 宿主；窗口激活受桌面防抢焦点策略限制。
Linux 桌面集成（特性位 32）可通过 `BrowserOptions.LinuxApplicationId` 创建带应用标识的 GTK 应用窗口，并用 `SetWindowIcon()` 设置 PNG 等 GdkPixbuf 支持的图片。宿主负责安装同名 `.desktop` 入口与图标，确保 Wayland Dock 能按应用 ID 查到图标；Windows 仍使用 ICO。

### Agent 窗口示例：wd-code

新增 [samples/wd-code](samples/wd-code/README.md)：普通 C# 控制台项目引用本框架，通过 C# API 创建原生窗口、加载内嵌 Web 页面，支持 NativeAOT。不使用 ASP.NET Core 或本地 HTTP 服务，页面与桥接库均内嵌，发布为单 EXE，启动时释放到用户数据目录；Windows 仍需要 WebView2 Runtime。当前先实现响应式页面、本地任务记录、主题及上下文交互；模型与工具执行尚未接入。

```powershell
dotnet run --project .\samples\wd-code\wd-code.csproj
```

运行后直接打开应用窗口。页面资源在启动时从 EXE 释放到用户数据目录，无需单独分发。

### 浏览器框架

- 独立原生窗口、嵌入原生父控件、调整大小、关闭与释放。
- 加载绝对 URL、本地 `file:` URL、HTML。
- JavaScript 执行、字符串双向通信、导航完成和错误事件。`SendMessage` 限定创建线程；`PostMessage`、`SendMessageAsync` 和 `InvokeAsync` 支持从任意线程排队。
- `BrowserApplication` 在同一 UI 线程统一派发多个浏览器及托盘事件；窗口关闭、托盘保活和应用退出相互独立。
- **Windows 本地应用模式**：`LocalApplication` 内存资源目录、隔离 HTTPS origin、固定 CSP、显式注册的类型化异步命令。无需 HTTP 服务，不读取任意磁盘路径。远程跳转、子框架导航、弹窗、下载和浏览器权限请求默认拒绝。
- 所有浏览模式默认阻止非输入区的整页 Ctrl+A / Command+A（含 URL、`file:`、HTML 和本地应用），但展示文本可拖选复制；输入框、文本域与可编辑区域保留选择/全选。按钮、导航及标记 `data-wd-no-select` 的区域禁止发起选择，其他界面区域可由页面 CSS 设置 `user-select:none`。这属于交互限制，不是防复制安全机制。策略在原生文档初始化路径注入，需更新桥接动态库并重启应用；将桥接库内嵌到 EXE 的宿主还需重新构建或发布 EXE。
- `PolicyDenied`、`ProcessFailed` 和 `ApplicationCommandFailed` 提供策略及故障通知；本地应用可显式 `ReloadApplication`。能力、限制和使用方式见 [本地应用资源与命令](docs/local-applications.zh-CN.md)。
- 独立原生托盘：用户定义的菜单、子菜单、分隔线、禁用/勾选状态、每项 `Click` 事件，支持运行时替换菜单。
- Avalonia 控件支持 `Source` 绑定，挂载、卸载与重新创建。
- 默认保留浏览器原生右键菜单；应用可通过 `BrowserOptions.EnableDefaultContextMenu = false` 关闭。关闭仅影响交互，不构成安全边界。
- 静态 P/Invoke、`UnmanagedCallersOnly` 回调、源码生成的字符串 JSON 编解码，无反射驱动的互操作。
- **Windows x64 已在当前环境完成原生编译、托管构建及 NativeAOT 运行验证；具体结果见下文“验证”。macOS、Linux 提供了后端源码，但必须在目标系统编译和实机验证后再用于生产。**
- Linux 嵌入使用 GTK3 `GtkPlug` / XEmbed，**仅支持 X11**；Avalonia Wayland 嵌入尚未实现。独立 GTK 窗口不使用 XEmbed。
- macOS 使用 AppKit，必须在进程主线程运行。Windows 必须使用 STA 线程。
- `UserDataDirectory` 配置 Windows、Linux 的持久化目录；macOS 当前使用 WKWebView 默认数据存储，不支持自定义目录。
- `ExecuteJavaScript` 是执行接口，不返回表达式结果；需要结果时通过消息桥回传。WebView2 的脚本 API 不保证将 JavaScript 语言级异常作为失败返回，需要页面自行捕获并回传。
- 通用下载管理、可配置弹窗/导航/权限授权、自定义任意资源处理器和 Wayland 嵌入尚未提供。本地应用模式提供的是固定拒绝策略，不是这些功能的完整替代；该模式目前不支持 macOS/Linux，会明确抛出不支持异常。

## Windows 独立窗口接口

独立窗口默认使用 PerMonitorV2 DPI 感知，`dotnet` 直接加载 DLL 也不依赖 EXE 清单。
创建窗口时临时切换线程 DPI 上下文并恢复，不修改宿主进程/线程的默认设置；嵌入窗口沿用父 HWND 的 DPI 上下文。
独立窗口处理 `WM_DPICHANGED` 的建议物理像素尺寸，并通知 WebView2 窗口位置变化。
自定义标题栏的最大化客户区根据 `WM_NCCALCSIZE` 提供的目标矩形选择屏幕工作区，
不能根据仍处于最小化/旧位置的 HWND 选择，否则多屏恢复可能把客户区放到另一屏，导致白屏。
Windows 在显示、恢复、激活、窗口位置变化及系统唤醒后，合并排队校正 WebView2 可见状态，
以消息处理后的实际 HWND 可见性和最小化状态为准；恢复时同步有效客户区、位置并重绘子窗口。
不通过重新导航恢复画面，也不向最小化的 WebView 提交零尺寸，保留页面草稿及内存状态。
这不等于渲染进程崩溃重建；进程故障仍通过 `ProcessFailed` 交给宿主处理。
托盘事件窗口同样在局部 PerMonitorV2 上下文中创建，系统菜单及托盘图标操作使用各自窗口的 DPI，
不要求调用者修改进程 DPI；宿主自行读取/设置 HWND 坐标时仍应使用对应窗口的 DPI 上下文，避免坐标虚拟化。

```csharp
using var browser = new BrowserView(new BrowserOptions
{
    UseCustomTitleBar = true,
    CenterOnCursorScreen = true // 首次显示前已在鼠标所在屏幕创建，避免主屏闪现。
});
browser.SetWindowIcon("app.ico");
browser.SetWindowTheme(dark: true, backgroundRgb: 0x1E1F1D);
browser.Closing += (_, args) =>
{
    args.Cancel = true;
    browser.Hide(); // 应用选择关闭隐藏到托盘；框架不强制此策略。
};
browser.WindowStateChanged += (_, _) => Console.WriteLine(browser.WindowState);
// 页面按钮或已有消息桥调用：
browser.Maximize(); // Restore(), Minimize(), Show(), Hide(), Activate()
```

`UseCustomTitleBar` 默认关闭；开启后页面占满客户区，保留原生缩放边框、DWM 阴影、Windows 11 圆角，
最大化使用屏幕工作区（避开任务栏）。标题栏 HTML、主题和页面命令授权由应用负责；框架不会自动接受网页发来的窗口命令。
`SetWindowTheme(bool dark, uint backgroundRgb, bool followSystem = false)` 仅支持独立 Windows 窗口及带功能位 8 的原生桥接库。
颜色为不含透明度的 `0xRRGGBB`，同步原生擦除背景、WebView2 默认背景及 DWM 深色外观，
并设置浏览器配置文件的首选配色（浏览器菜单和网页 `prefers-color-scheme`）；共享配置文件的 WebView 会共享首选配色。
可在控制器创建完成前设置，也可运行时切换，不重新加载页面；页面本身的 CSS 仍由应用管理。
`followSystem: true` 保留浏览器自动配色，应用应监听系统主题变化并更新 `dark` 和背景颜色；
不要用显式深浅配色替代自动模式，否则网页 `matchMedia` 将无法继续感知系统主题。
深色浏览器可能为透明网页使用自身的深色画布，要求精确页面颜色时应同时设置网页 CSS 背景。
该接口不改变创建窗口前的背景或 Windows 动画；不支持的旧版 Windows DWM 深色属性会保持系统外观。
`BeginDrag()` 应在按下左键并开始移动时调用；`BeginResize(BrowserResizeEdge)` 提供八个边/角；
`ShowSystemMenu()` 在鼠标位置显示系统菜单。`Show()` 会还原最小化窗口并保留最大化状态；
`Activate()` 单独请求前台激活，Windows 拒绝时抛出异常。
`CenterOnCursorScreen()` 将普通窗口放到鼠标所在显示器的工作区中央（避开任务栏），
保留当前物理像素尺寸，仅在过大时缩至工作区宽、高的 90%；不自动显示或激活，也不持续跟随鼠标。
最小化或最大化窗口须先显式 `Restore()`，否则报错。
启动居中应设置 `BrowserOptions.CenterOnCursorScreen = true`（默认关闭，仅 Windows 独立窗口）：
框架在创建 HWND 前计算目标工作区和物理边界，直接在目标屏创建，再首次显示；
不先在默认屏显示后搬移。此选项需要支持 feature bit 4 的新版原生桥接库，旧库会明确报错。
`CenterOnCursorScreen()` 方法仍用于已有窗口的主动重新定位；托盘恢复不会强制居中。
鼠标坐标、工作区和窗口定位统一使用窗口的 DPI 上下文；跨屏 DPI 切换完成后重新应用明确的物理边界，
避免 `WM_DPICHANGED` 的建议缩放尺寸覆盖居中结果，不改变宿主 DPI 默认设置。
`Closing` 在创建线程的事件循环中派发，覆盖系统关闭、Alt+F4 和系统菜单；未取消则关闭。
显式 `Close()` / `Dispose()` 始终关闭且不触发 `Closing`，用于托盘“退出”。
`WindowStateChanged` 按原生最小化/最大化/还原转换派发，读取 `WindowState` 得到当前状态。
所有窗口接口限定创建线程，关闭/释放后操作会报错。

以上窗口管理 API 目前仅支持 Windows 独立窗口，`SupportsWindowManagement` 可检测能力；
嵌入模式、macOS/Linux 调用会明确抛出不支持异常，自绘标题栏选项也会提前拒绝。
桥接库通过 ABI 4 的新增 feature bit 2 暴露接口，须重新编译原生库；未更新的库不会被误当作支持窗口管理。
不需要自绘标题栏的既有应用、默认关闭行为和嵌入宿主事件循环保持不变。

Windows 桌面会话下运行 DPI、嵌入隔离和窗口生命周期回归：

```powershell
$env:WB_NATIVE_TESTS = '1'
dotnet test .\tests\WPFDevelopers.WebBrowser.Tests --filter "FullyQualifiedName~NativeWindowTests|FullyQualifiedName~CoreContractTests"
```

居中回归会遍历当前连接的显示器，检查不同宿主 DPI 上下文、原生/自绘标题栏、
隐藏窗口及过大窗口的物理边界；启动回归通过线程 CBT 钩子检查 HWND 创建及首次激活前的边界，
确认不是显示后才移到目标屏。测试会临时移动鼠标并在结束时恢复位置；
验证混合缩放需连接不同 DPI 的显示器，不会自动修改系统显示配置。

## 构建前提

通用：.NET 8 SDK、CMake 3.21+。项目通过 `global.json` 选择已安装的 .NET 8 SDK。

| 平台 | 原生编译依赖 | 运行依赖 |
|---|---|---|
| Windows | Visual Studio C++ 桌面开发工作负载、Windows SDK；脚本还原固定版本 WebView2 SDK | Microsoft Edge WebView2 Evergreen Runtime |
| macOS | Xcode Command Line Tools、支持 WKWebView 的 macOS SDK | 系统 AppKit / WebKit |
| Linux | C++17 编译器、pkg-config、GTK3、WebKitGTK 4.1 和 Ayatana AppIndicator 开发包 | GTK3、WebKitGTK 4.1、Ayatana AppIndicator 与图形会话；嵌入要求 X11，托盘要求 StatusNotifier 宿主 |

Debian / Ubuntu 的原生依赖示例（以发行版实际包名为准）：

```sh
sudo apt-get install build-essential cmake pkg-config libgtk-3-dev libwebkit2gtk-4.1-dev libayatana-appindicator3-dev
```

**NativeAOT 不等于没有原生依赖**：发布后不需要安装 .NET 或 Avalonia，但仍需桥接动态库和系统 WebView 引擎。不要只分发可执行文件。

## Windows：本地应用资源与类型化命令

```powershell
.\scripts\build-native.ps1
dotnet run --project .\samples\LocalApp\LocalApp.csproj
dotnet publish .\samples\LocalApp\LocalApp.csproj -c Release -r win-x64 -o .\artifacts\publish\localapp-win-x64
.\artifacts\publish\localapp-win-x64\LocalApp.exe --smoke-test
```

示例使用内存中的 HTML / ES module，通过 `wdHost.request('greet', {Name:'NativeAOT'})` 调用显式注册的 C# 处理器；请求和结果使用源码生成 JSON 元数据。成功输出 `local-application-aot-ok` 后关闭。页面资源无需释放到磁盘，但 WebView2 的用户配置目录仍会持久化；发布输出仍包含原生桥接 DLL。预览版 Visual Studio 的 NativeAOT 工具链处理方式见下一节。

## Windows：独立控制台 / AOT

在项目根目录执行：

```powershell
.\scripts\build-native.ps1
dotnet build .\WPFDevelopers.WebBrowser.sln -c Release
dotnet publish .\samples\Standalone\Standalone.csproj -c Release -r win-x64 -o .\artifacts\publish\standalone-win-x64
.\artifacts\publish\standalone-win-x64\Standalone.exe
```

原生输出放在 `artifacts/native/<rid>/`，仓库构建规则会复制到对应构建和发布目录。支持 `build-native.ps1 -Architecture arm64` 或 `x86`；发布 RID 必须与库架构一致。.NET 8 的 NativeAOT Windows 示例以 x64 / arm64 为目标，x86 桥接用于非 AOT 宿主。

如果只有预览版 Visual Studio，旧版 .NET NativeAOT 工具可能无法自动定位链接器。在 **对应架构的 Visual Studio Developer Command Prompt** 中执行发布，并追加 `-p:IlcUseEnvironmentalTools=true` 使用该终端的工具链。也可在同一个 `cmd.exe` 进程中先调用对应的 `vcvars64.bat`，再带此参数执行 `dotnet publish`；不要在另一个终端初始化工具链。

独立使用只引用：

```xml
<ProjectReference Include="..\src\WPFDevelopers.WebBrowser.Core\WPFDevelopers.WebBrowser.Core.csproj" />
```

示例：

```csharp
using WPFDevelopers.WebBrowser;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var browser = new BrowserView(new BrowserOptions
        {
            Title = "Independent WebView",
            Width = 1024,
            Height = 768,
            EnableDefaultContextMenu = false
        });
        browser.MessageReceived += (_, text) => browser.SendMessage($"C#: {text}");
        browser.NavigateToHtml("""
            <!doctype html><meta charset="utf-8">
            <button onclick="window.external.sendMessage('Hello')">Send</button>
            <script>
              window.addEventListener('message', event => console.log(event.data));
            </script>
            """);
        browser.Run();
    }
}
```

`Run(CancellationToken)` 可用于超时或外部取消；取消会抛出 `OperationCanceledException`，由调用方的 `using` 释放窗口。不要把同步入口改成顶层 `await` 后再创建浏览器，否则可能离开主线程 / STA。

### 多窗口、托盘保活与后台任务

在同一 UI 线程创建多个窗口或托盘后，使用统一入口：

```csharp
using var first = new BrowserView(new BrowserOptions { Title = "First" });
using var second = new BrowserView(new BrowserOptions { Title = "Second" });
first.NavigateToHtml("<h1>First</h1>");
second.NavigateToHtml("<h1>Second</h1>");
BrowserApplication.Run();
```

此入口在所有窗口关闭且所有托盘已释放时返回。`BrowserApplication.Exit()` 必须在正在运行的 UI 线程调用，只请求退出循环，不自动关闭或释放对象；所有者继续负责 `Dispose`。原有 `browser.Run()` / `tray.Run()` 仍按该实例的生命周期返回，但也会派发同线程其他实例的通知。不允许嵌套运行循环，也不能用独立循环接管嵌入控件。

后台任务可以 `await browser.InvokeAsync(action, token)` 或 `await browser.SendMessageAsync(text, token)`。工作始终排队，由所属 UI 线程运行；**不要在该 UI 线程同步等待这些 Task**。取消只撤销尚未开始的工作；工作开始后等待其正常完成或失败，不中断 UI 回调。关闭或释放浏览器会使未开始及后续提交的可等待工作明确失败。

`SendMessageAsync` 完成仅表示 UI 线程已向引擎提交脚本，不表示 JavaScript 已接收、执行成功或返回业务结果。`PostMessage` 不提供回执，其执行异常从 UI 事件派发入口传播，关闭时未开始的消息会被丢弃；需要可靠结果时使用可等待接口。

事件通知和 UI 工作每个实例每轮各处理最多 128 项，避免一个实例的持续消息饿死其他窗口。当前队列没有容量上限，生产者仍需自行节流；跨线程提交暂不主动唤醒原生循环，依赖现有短周期事件泵，外部宿主仍须定期派发。主动唤醒、容量策略和结构化 IPC 是后续阶段，详见改造路线。

## macOS / Linux

在对应系统的 shell 中运行：

```sh
sh scripts/build-native.sh
dotnet publish samples/Standalone/Standalone.csproj -c Release -r linux-x64 -o artifacts/publish/standalone-linux-x64
```

macOS 将 RID 换为 `osx-arm64` 或 `osx-x64`，Linux ARM64 使用 `linux-arm64`。脚本根据本机 OS / CPU 构建；不支持用 Windows 直接交叉编译其他系统的浏览器引擎。macOS 示例是本地命令行可执行文件，不自动生成 `.app`、签名或公证。

## 跨平台托盘与用户菜单

托盘位于 **Core**，不需要创建 `BrowserView`，也不依赖 Avalonia、WinForms 或 WPF。三个原生后端分别使用：

| 平台 | 托盘与菜单实现 |
|---|---|
| Windows | `Shell_NotifyIcon`、隐藏的消息窗口与原生 `HMENU`；Explorer 重启后尝试重新注册 |
| macOS | `NSStatusBar` / `NSStatusItem` 与 `NSMenu` |
| Linux | Ayatana AppIndicator、GTK 菜单与 D-Bus StatusNotifier；不是已弃用的 `GtkStatusIcon` |

只需引用 Core：

```csharp
using WPFDevelopers.WebBrowser;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var tray = new TrayIcon(new TrayOptions
        {
            ToolTip = "My application"
            // IconPath = absoluteIconPath
        });

        var open = new TrayMenuItem("Open");
        open.Click += (_, _) => Console.WriteLine("Implement your own action here");

        var settings = new TrayMenuItem("Settings")
        {
            Items = [
                new TrayMenuItem("Notifications")
                {
                    IsCheckable = true,
                    IsChecked = true
                },
                new TrayMenuItem("Unavailable") { IsEnabled = false }
            ]
        };
        settings.Items[0].Click += (_, _) => Console.WriteLine("Notification setting clicked");

        var quit = new TrayMenuItem("Quit");
        quit.Click += (_, _) => tray.Dispose();
        tray.SetMenu([open, settings, TrayMenuItem.Separator(), quit]);
        tray.Run();
    }
}
```

使用规则：

- 菜单项 `Click` 和托盘 `DoubleClick` 由创建线程派发，事件处理器可执行用户代码、替换菜单或释放托盘；异常直接传播给消息循环调用方，不穿过原生回调边界。
- Windows 可订阅 `tray.DoubleClick`，双击图标触发事件，不弹出菜单。订阅后，左键单击等待系统双击间隔再弹菜单，右键和键盘选择仍立即弹菜单；移除最后一个处理器后恢复原有单击行为，并取消尚未打开的延迟菜单。未订阅时保持原有行为。此可选扩展需要重建原生桥接库；macOS / Linux 暂不支持，订阅时明确抛出 `PlatformNotSupportedException`。Core 不自动显示任何窗口，显示、恢复和激活策略由应用决定。
- `SetMenu` 一次性替换完整菜单。菜单定义的文字和状态是不可变配置；改变状态时创建新配置再调用 `SetMenu`。**勾选状态不自动切换**，用户在 `Click` 中更新自己的业务状态并重建菜单，避免三平台行为不一致。完整示例见 `samples/TrayDemo`。
- Windows 托盘菜单的普通菜单项最小内容高度为 32 DIP，按托盘宿主窗口 DPI 缩放；文字、选中背景、勾选和键盘导航仍由系统绘制与处理。分隔线保持系统默认高度，macOS / Linux 菜单不受影响。
- Windows 可调用 `tray.SetMenuTheme(dark: true/false)` 启用圆角外形的自绘菜单，最小内容高度为 28 DIP、最小内容宽度为 120 DIP，包含浅色 / 深色配色；选中背景铺满整行，行间及行左右无额外间距，仅保留系统菜单外层的上下留白和文字边距。菜单命令、键盘导航和关闭行为仍由系统管理。其他平台调用此方法会明确抛出 `PlatformNotSupportedException`。此可选扩展需要重建原生桥接库。
- 主题菜单使用 `TPM_NOANIMATION` 关闭弹出动画；鼠标左/右键释放或 Enter 确认可用叶子项时，通过仅在本线程菜单循环期间安装的 `WH_MSGFILTER` 先 `EndMenu()`，再派发一次命令，绕过独立的系统选中项淡出（`SysFader`），避免收起后的白色长条。子菜单展开、禁用项、取消和非主题菜单保留系统处理，不修改 Windows 全局动画设置。
- 子菜单父项和分隔线不触发 `Click`；禁用父项也会禁用其后代。最多 1024 项、16 层子菜单，不允许循环或重复使用同一个菜单项实例。
- 替换菜单后，旧菜单中已排队但未派发的点击会被丢弃，不会误触发新菜单项。
- `SetToolTip`、`SetIcon` 可运行时更新；`SetMenu([])` 清空菜单。创建或同步更新失败直接抛出异常；异步错误通过 `Error` 事件报告，未订阅时抛出。
- `IconPath` 为绝对路径：Windows 使用 `.ico`，macOS 使用系统可解码的图像（推荐 PNG），Linux 推荐 PNG。`null` 使用默认图标。macOS 默认模板图标适应深浅菜单栏，彩色图标可设置 `IsTemplateIcon = false`，或调用 `SetIcon(path, false)`。
- Tooltip 长度统一限制为 127 个 UTF-16 字符，不能包含空字符；macOS 显示为按钮提示，Linux 设置为指示器标题及图标描述，是否显示悬停提示由桌面宿主决定。
- Windows 在创建线程使用 STA，macOS 必须在进程主线程；所有方法和释放都在创建线程执行。托盘必须显式 `Dispose`，通常通过 `using` 管理。每个托盘可独立释放。
- **托盘不会自动改变窗口关闭行为**。`BrowserView.Run()` 在浏览器关闭后仍会返回。如果希望此后托盘继续运行，可接着调用 `tray.Run()`；关闭、最小化或隐藏窗口等策略由应用自己决定。

消息循环有三种接入方式：

1. **纯控制台托盘**：调用 `tray.Run(cancellationToken)`，在菜单事件中 `Dispose` 结束循环；取消令牌会抛出 `OperationCanceledException`，由调用方释放实例。
2. **现有独立浏览器**：同线程创建托盘，`BrowserView.Run()` / `ProcessEvents()` 会自动派发该线程托盘事件，无需启动第二个循环。
3. **Avalonia**：使用可选适配层的 `AvaloniaTrayIcon`，它通过 UI 定时器派发事件，不要求存在 WebView。应用退出时释放适配器，不要另外释放它持有的 `Icon`，也不要调用独立的 `Run()`。

```csharp
using Avalonia.Controls;

var tray = new WPFDevelopers.WebBrowser.Avalonia.AvaloniaTrayIcon(
    new TrayOptions { ToolTip = "Avalonia application" });
void ShowWindow(object? sender, EventArgs e)
{
    desktop.MainWindow!.Show();
    if (desktop.MainWindow.WindowState == WindowState.Minimized)
        desktop.MainWindow.WindowState = WindowState.Normal;
    desktop.MainWindow.Activate();
}
var open = new TrayMenuItem("Show window");
open.Click += ShowWindow;
if (OperatingSystem.IsWindows())
    tray.Icon.DoubleClick += ShowWindow;
var quit = new TrayMenuItem("Quit");
quit.Click += (_, _) => desktop.Shutdown();
tray.Icon.SetMenu([open, TrayMenuItem.Separator(), quit]);
desktop.Exit += (_, _) => tray.Dispose();
```

其他原生宿主可在自身 UI 循环定期调用 `tray.ProcessEvents()`；Windows/macOS 需要宿主已经泵送原生消息，Linux 此方法会额外泵送 GTK。

运行与 AOT 发布：

```powershell
dotnet run --project .\samples\TrayDemo
dotnet publish .\samples\TrayDemo\TrayDemo.csproj -c Release -r win-x64 -o .\artifacts\publish\tray-win-x64
dotnet run --project .\samples\AvaloniaDemo -- --tray
```

Linux 托盘需要图形会话、D-Bus session bus，以及实现 `org.kde.StatusNotifierWatcher` 的桌面托盘宿主。KDE 等桌面通常自带；GNOME 通常需要启用 AppIndicator 扩展。没有宿主时创建失败并给出明确错误；不宣称注册成功就一定显示图标。Wayland 下的托盘使用 StatusNotifier 协议，不依赖 XEmbed，但是否可用取决于 GTK 后端、桌面宿主及显示会话；**这不代表 WebView 的 Wayland 嵌入已受支持**。macOS/Linux 的后端源码仍需在相应系统实机验证。

**版本兼容：**当前原生桥接 ABI 为 4。请将托管包与原生库一起更新，不要混用旧 ABI 库；版本检查会明确拒绝不兼容的桥接。Linux 的桥接库仍依赖 Ayatana AppIndicator。

## Avalonia 引用

只在 Avalonia 应用引用适配包：

```xml
<ProjectReference Include="..\src\WPFDevelopers.WebBrowser.Avalonia\WPFDevelopers.WebBrowser.Avalonia.csproj" />
```

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:browser="clr-namespace:WPFDevelopers.WebBrowser.Avalonia;assembly=WPFDevelopers.WebBrowser.Avalonia">
  <browser:WebBrowser Source="https://example.com" />
</Window>
```

或通过代码调用 `NavigateToHtml`、`ExecuteJavaScript`、`SendMessage`，订阅 `NavigationCompleted`、`MessageReceived` 和 `Error`。脚本执行和发送消息应在页面导航完成后进行。`Options` 在原生控件创建前设置，创建后修改不会重建实例。`NavigateToHtml` 的内容会在重新挂载时恢复；后续改变 `Source` 会切换回 URL 导航。

运行示例：

```powershell
dotnet run --project .\samples\AvaloniaDemo
```

不要对嵌入控件调用独立窗口的 `Run()`。适配器使用 Avalonia 的 Windows / macOS 事件循环，Linux 额外泵送 GTK 事件，并定时把原生通知派发到 Avalonia UI 线程。

这是原生子窗口控件，有 **airspace** 限制：不能保证 Avalonia 绘制内容覆盖在 WebView 上方，也不支持把控件当作普通 Avalonia 图元任意旋转或透明合成。

Windows 宿主需要包含声明 Windows 10 兼容性的应用清单，否则 Avalonia 自身的原生子窗口可能无法创建。两个示例已配置 `samples/app.manifest`，已有 Avalonia 项目请保留模板的 `app.manifest` 并检查 `supportedOS` 声明。该清单还启用了 PerMonitorV2 DPI 感知。

## 生命周期、错误与通信

- 所有操作，包括 `Dispose`，都必须在创建线程执行；嵌入场景由宿主管理释放。独立实例必须使用 `using`。
- 原生回调只排队，用户事件由 `Run` / `ProcessEvents` 分发，避免托管异常穿过原生引擎边界。事件处理器异常直接传播给宿主；未订阅 `Error` 时，错误将抛为异常。
- 外部宿主若直接使用 `CreateEmbedded`，必须在 UI 线程定期调用 `ProcessEvents`。实例入口或 `BrowserApplication.ProcessEvents()` 均会统一派发该线程已登记的浏览器和托盘；Windows/macOS 原生消息仍由宿主事件循环泵送。原生父句柄类型分别是 HWND、NSView*、X11 XID。
- 初始化早期允许 `Navigate` / `NavigateToHtml`；Windows 在异步 WebView2 创建完成后执行最近一次请求。
- 页面到 C#：`window.external.sendMessage(string)`；C# 到页面：`SendMessage(string)`，页面订阅 `window` 的 `message` 事件。字符串会经过 JavaScript 转义，不直接拼接未转义脚本。
- 普通字符串消息桥不自动暴露文件系统或任意 .NET 方法，也不携带可信来源上下文；加载不可信远程内容时，不要把 `MessageReceived` 直接映射为特权操作。Windows 本地应用命令走独立路径：原生接收点校验引擎提供的顶层消息来源，导航时撤销文档代次，只有显式注册的命令可执行；这些约束不自动扩展到普通浏览模式。
- 默认不开启开发工具；macOS 开启检查功能需要 macOS 13.3+。

## 测试与验证

```powershell
dotnet test .\tests\WPFDevelopers.WebBrowser.Tests -c Release
.\artifacts\publish\standalone-win-x64\Standalone.exe --smoke-test
```

契约测试覆盖 Core 不依赖 UI 框架及无效参数校验。队列测试覆盖顺序、取消、异常、停止、并发竞争与单轮处理预算；Windows 生命周期测试覆盖多窗口派发、关闭后创建新窗口、原生关闭、托盘保活与可等待调度。冒烟测试实际打开系统 WebView，加载 HTML，通过后台任务提交 `SendMessageAsync`，然后进行带引号、反斜杠、换行、中文、空字符和 emoji 的 C# → JavaScript → C# 往返；成功收到 `native-aot-ok` 后关闭并返回 0，20 秒超时或异常返回非零。需要可交互的桌面会话，不适合无显示服务器直接运行。Avalonia 示例也接受 `--smoke-test`，用于验证实际嵌入控件的双向通信，成功后退出码为 0。

Windows 原生生命周期测试通过 `WB_NATIVE_TESTS=1` 显式启用；普通运行会清晰标记为跳过。目标系统的原生编译、生命周期测试及冒烟运行是发布前提，不能以托管编译通过替代三平台验证。

托盘测试也通过 `WB_NATIVE_TESTS=1` 启用 Windows 实机部分：

```powershell
$env:WB_NATIVE_TESTS = '1'
dotnet test .\tests\WPFDevelopers.WebBrowser.Tests -c Release
```

包括原生菜单命令路由、子项/禁用状态、原子菜单更新失败、旧事件失效、用户事件异常、回调中释放、浏览器消息循环与纯托盘消息循环、跨线程保护，以及真实菜单展开期间通过宿主定时器替换/释放托盘。NativeAOT 托盘示例的 `--smoke-test` 模式要求在 30 秒内通过 Quit 菜单退出，否则超时失败；该模式不会自行触发用户菜单事件。

此前 Windows x64 环境验证结果（1.2.0 / ABI 3；本次 ABI 4 变更单独验证）：

| 验证项 | 结果 |
|---|---|
| Windows x64 原生桥接 Release 编译 | 此前通过，由 `scripts/build-native.ps1` 重建 ABI 3 |
| 整个托管解决方案 Release 构建 | 本轮受现有缺失的 `samples/wd-code/wd-code.csproj` 引用阻塞；不计为通过 |
| 本轮 Core、测试项目、Avalonia 适配与示例的定向构建 | 通过，Avalonia 示例 Release 构建 0 警告、0 错误 |
| 契约、UI 队列、托盘、Windows 生命周期、本地资源与命令测试 | 最新完整回归 74 项通过，0 失败、0 跳过；包含实测 30 秒期限、页面取消、导航失效、下载取消、定位权限拒绝及 HTML / file / 应用页面的正文全选限制 |
| 独立控制台 NativeAOT 发布及全字符消息往返 | 本轮通过，后台提交消息、统一事件循环，退出码 0 |
| LocalApp NativeAOT 发布及内存 ES module → 类型化命令 → 页面 | 本轮通过，输出 `local-application-aot-ok`，退出码 0 |
| Avalonia 实际嵌入及消息往返 | 本轮普通 `--smoke-test` 与本地命令 `--local-app-smoke-test` 均通过，退出码 0 |
| Core / Avalonia NuGet 1.2.0 打包 | 本轮通过；包内同时包含使用文档 |
| 仓库外控制台只引用 Core NuGet 1.2.0 包 | 本轮通过，无项目引用及仓库复制规则；自动加载原生资产并完成本地命令，输出 `nuget-local-app-ok`，退出码 0 |
| 纯托盘 NativeAOT 发布、原生菜单命令 → 用户事件 → 退出 | 前期验证通过；本轮未重新发布独立托盘 AOT，不计作 1.2.0 发布验证 |
| Avalonia 同时创建托盘与 WebView，通信和退出释放 | 本轮 `--smoke-test --tray` 通过，退出码 0 |
| macOS / Linux 原生构建与运行 | 当前 Windows 环境未验证 |

已知诊断：前期在 Avalonia 示例退出时观察到 WebView2 的 `Chrome_WidgetWin_0` 注销失败（1412）日志；消息往返完成、应用退出码为 0。本轮冒烟均以 0 退出，但不据此宣称该引擎日志已修复，仍需跨 WebView2 版本检查。

自动化菜单命令验证使用目标进程的原生事件窗口，不向整个桌面注入鼠标/键盘输入；不等同于人工验证各桌面的托盘位置、主题和所有交互细节。macOS/Linux 尚未在本环境编译运行托盘后端。

## 打包

先在各目标系统构建桥接库，收集到 `artifacts/native/<rid>/`，然后执行：

```powershell
dotnet pack .\src\WPFDevelopers.WebBrowser.Core -c Release -o .\artifacts\packages
dotnet pack .\src\WPFDevelopers.WebBrowser.Avalonia -c Release -o .\artifacts\packages
```

Core 包将桥接库放入 NuGet 标准 `runtimes/<rid>/native/` 路径；消费包的应用不需要仓库中的复制规则。只收集 Windows 原生文件时，包就只有 Windows 原生资产，不能把它当作已具备三平台二进制的发行包。
