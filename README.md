# WPFDevelopers.WebBrowser

WebView”架构，从零实现的独立浏览器框架。**名称沿用当前项目，但 Core 不依赖 WPF、WinForms 或 Avalonia。**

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

### Agent 窗口示例：wd-code

新增 [samples/wd-code](samples/wd-code/README.md)：普通 C# 控制台项目引用本框架，像使用 Photino.NET 一样创建原生窗口、加载内嵌 Web 页面，支持 NativeAOT。不使用 ASP.NET Core 或本地 HTTP 服务，页面与桥接库均内嵌，发布为单 EXE，启动时释放到用户数据目录；Windows 仍需要 WebView2 Runtime。当前先实现响应式页面、本地任务记录、主题及上下文交互；模型与工具执行尚未接入。

```powershell
dotnet run --project .\samples\wd-code\wd-code.csproj
```

运行后直接打开应用窗口。页面资源在启动时从 EXE 释放到用户数据目录，无需单独分发。

### 浏览器框架

- 独立原生窗口、嵌入原生父控件、调整大小、关闭与释放。
- 加载绝对 URL、本地 `file:` URL、HTML。
- JavaScript 执行、字符串双向通信、导航完成和错误事件。
- 独立原生托盘：用户定义的菜单、子菜单、分隔线、禁用/勾选状态、每项 `Click` 事件，支持运行时替换菜单。
- Avalonia 控件支持 `Source` 绑定，挂载、卸载与重新创建。
- 静态 P/Invoke、`UnmanagedCallersOnly` 回调、源码生成的字符串 JSON 编解码，无反射驱动的互操作。
- **Windows x64 已在当前环境完成原生编译、托管构建及 NativeAOT 运行验证；具体结果见下文“验证”。macOS、Linux 提供了后端源码，但必须在目标系统编译和实机验证后再用于生产。**
- Linux 嵌入使用 GTK3 `GtkPlug` / XEmbed，**仅支持 X11**；Avalonia Wayland 嵌入尚未实现。独立 GTK 窗口不使用 XEmbed。
- macOS 使用 AppKit，必须在进程主线程运行。Windows 必须使用 STA 线程。
- `UserDataDirectory` 配置 Windows、Linux 的持久化目录；macOS 当前使用 WKWebView 默认数据存储，不支持自定义目录。
- `ExecuteJavaScript` 是执行接口，不返回表达式结果；需要结果时通过消息桥回传。WebView2 的脚本 API 不保证将 JavaScript 语言级异常作为失败返回，需要页面自行捕获并回传。
- 这不是完整的 Photino API 替代：下载、弹窗、多窗口统一消息循环、资源协议、导航拦截、权限管理和 Wayland 嵌入尚未提供。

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
            Height = 768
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

- `Click` 由创建线程派发，事件处理器可执行用户代码、替换菜单或释放托盘；异常直接传播给消息循环调用方，不穿过原生回调边界。
- `SetMenu` 一次性替换完整菜单。菜单定义的文字和状态是不可变配置；改变状态时创建新配置再调用 `SetMenu`。**勾选状态不自动切换**，用户在 `Click` 中更新自己的业务状态并重建菜单，避免三平台行为不一致。完整示例见 `samples/TrayDemo`。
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
var tray = new WPFDevelopers.WebBrowser.Avalonia.AvaloniaTrayIcon(
    new TrayOptions { ToolTip = "Avalonia application" });
var quit = new TrayMenuItem("Quit");
quit.Click += (_, _) => desktop.Shutdown();
tray.Icon.SetMenu([quit]);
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

**版本兼容：**1.1.0 的原生桥接 ABI 已升级为 2。请将托管包与原生库一起更新，不要混用旧版库；版本检查会明确拒绝不兼容的桥接。Linux 的桥接库现在还依赖 Ayatana AppIndicator。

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
- 外部宿主若直接使用 `CreateEmbedded`，必须在 UI 线程定期调用 `ProcessEvents`。原生父句柄类型分别是 HWND、NSView*、X11 XID。
- 初始化早期允许 `Navigate` / `NavigateToHtml`；Windows 在异步 WebView2 创建完成后执行最近一次请求。
- 页面到 C#：`window.external.sendMessage(string)`；C# 到页面：`SendMessage(string)`，页面订阅 `window` 的 `message` 事件。字符串会经过 JavaScript 转义，不直接拼接未转义脚本。
- 消息桥不自动暴露文件系统或任意 .NET 方法。加载不可信远程内容时，不要把消息直接映射为特权操作；应用必须控制允许访问的内容、验证消息格式及权限。当前尚未提供来源过滤和导航拦截 API。
- 默认不开启开发工具；macOS 开启检查功能需要 macOS 13.3+。

## 测试与验证

```powershell
dotnet test .\tests\WPFDevelopers.WebBrowser.Tests -c Release
.\artifacts\publish\standalone-win-x64\Standalone.exe --smoke-test
```

契约测试覆盖 Core 不依赖 UI 框架及无效参数校验。冒烟测试实际打开系统 WebView，加载 HTML，然后进行带引号、反斜杠、换行、中文、空字符和 emoji 的 C# → JavaScript → C# 往返；成功收到 `native-aot-ok` 后关闭并返回 0，20 秒超时或异常返回非零。需要可交互的桌面会话，不适合无显示服务器直接运行。Avalonia 示例也接受 `--smoke-test`，用于验证实际嵌入控件的双向通信，成功后退出码为 0。

Windows 原生生命周期测试通过 `WB_NATIVE_TESTS=1` 显式启用；普通运行会清晰标记为跳过。目标系统的原生编译、生命周期测试及冒烟运行是发布前提，不能以托管编译通过替代三平台验证。

托盘测试也通过 `WB_NATIVE_TESTS=1` 启用 Windows 实机部分：

```powershell
$env:WB_NATIVE_TESTS = '1'
dotnet test .\tests\WPFDevelopers.WebBrowser.Tests -c Release
```

包括原生菜单命令路由、子项/禁用状态、原子菜单更新失败、旧事件失效、用户事件异常、回调中释放、浏览器消息循环与纯托盘消息循环、跨线程保护，以及真实菜单展开期间通过宿主定时器替换/释放托盘。NativeAOT 托盘示例的 `--smoke-test` 模式要求在 30 秒内通过 Quit 菜单退出，否则超时失败；该模式不会自行触发用户菜单事件。

当前环境验证结果：

| 验证项 | 结果 |
|---|---|
| Windows x64 原生桥接 Release 编译 | 通过 |
| 整个托管解决方案 Release 构建 | 通过，0 警告、0 错误 |
| 契约、托盘与 Windows 原生生命周期测试 | 30 项通过 |
| 独立控制台 NativeAOT 发布及全字符消息往返 | 通过，退出码 0 |
| Avalonia 实际嵌入及消息往返 | 通过，退出码 0 |
| 仓库外控制台只引用 Core NuGet 包 | 通过，原生资产自动复制，退出码 0 |
| 纯托盘 NativeAOT 发布、原生菜单命令 → 用户事件 → 退出 | 通过，未创建浏览器窗口，退出码 0 |
| Avalonia 同时创建托盘与 WebView，通信和退出释放 | 通过，退出码 0 |
| macOS / Linux 原生构建与运行 | 当前 Windows 环境未验证 |

已知诊断：当前 WebView2 运行时在 Avalonia 示例退出时会输出 `Chrome_WidgetWin_0` 注销失败（1412）的引擎日志；消息往返完成、应用退出码为 0。该退出阶段日志尚未跨 WebView2 版本确认，生产使用前应在目标运行时进一步检查。

自动化菜单命令验证使用目标进程的原生事件窗口，不向整个桌面注入鼠标/键盘输入；不等同于人工验证各桌面的托盘位置、主题和所有交互细节。macOS/Linux 尚未在本环境编译运行托盘后端。

## 打包

先在各目标系统构建桥接库，收集到 `artifacts/native/<rid>/`，然后执行：

```powershell
dotnet pack .\src\WPFDevelopers.WebBrowser.Core -c Release -o .\artifacts\packages
dotnet pack .\src\WPFDevelopers.WebBrowser.Avalonia -c Release -o .\artifacts\packages
```

Core 包将桥接库放入 NuGet 标准 `runtimes/<rid>/native/` 路径；消费包的应用不需要仓库中的复制规则。只收集 Windows 原生文件时，包就只有 Windows 原生资产，不能把它当作已具备三平台二进制的发行包。
