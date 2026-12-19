# 窗口大小与自定义标题栏

Wivaryn 可以在创建窗口时设置标题和初始大小；Windows 独立窗口还支持自定义标题栏和原生窗口控制。本文的窗口管理示例应在创建 `BrowserView` 的 UI 线程上调用。

## 设置标题与初始大小

创建窗口时通过 `BrowserOptions` 指定：

```csharp
using var browser = new BrowserView(new BrowserOptions
{
    Title = "我的应用",
    Width = 1200,
    Height = 800,
    EnableDefaultContextMenu = false
});
```

也可以在应用目录创建 `wivaryn.json`，由前端项目直接维护窗口配置：

```json
{
  "title": "我的应用",
  "width": 1200,
  "height": 800,
  "enableDefaultContextMenu": false,
  "openExternalLinksInBrowser": true,
  "icon": "app-icon.png",
  "winIcon": "app-icon.ico"
}
```

```csharp
BrowserOptions options = BrowserOptions.Load();
using var browser = new BrowserView(options);
```

相对配置路径先在可执行文件目录查找，再在当前工作目录查找。`icon` 是 Windows `.ico` 或 Linux 可由 GdkPixbuf 加载的图片路径；macOS 会将相同配置用于 Dock 图标。

多平台项目通常只需配置通用 `icon` 和 Windows 格式覆盖 `winIcon`。模板将网页品牌图 `logo.png` 与带白色圆角背景的应用图标 `app-icon.png` / `app-icon.ico` 分开；Linux 和 macOS 在未配置 `linuxIcon`、`macIcon` 时会回退使用 `icon`，macOS 的 `dotnet wivaryn build` 也会用它生成 `.app` 的 Finder 图标。`winIcon` 覆盖 Windows 上的通用图标，因为 Windows 窗口图标目前要求 `.ico`。只有需要某个平台使用不同图片时，才设置 `linuxIcon` 或 `macIcon`。

### `wivaryn.json` 属性

| JSON 属性 | C# 属性 | 默认值 | 含义 |
|---|---|---|---|
| `title` | `Title` | `"Wivaryn"` | 原生窗口标题，也会作为窗口标题栏和任务栏显示的名称。 |
| `width` | `Width` | `1024` | 窗口创建时的初始宽度，单位由平台窗口系统解释，必须为正数。 |
| `height` | `Height` | `768` | 窗口创建时的初始高度，单位由平台窗口系统解释，必须为正数。 |
| `enableDeveloperTools` | `EnableDeveloperTools` | `false` | 是否启用 WebView 开发者工具。模板的 Debug 构建会额外启用此开关，Release 可通过 `dotnet wivaryn build -devtools` 启用。 |
| `enableDefaultContextMenu` | `EnableDefaultContextMenu` | `true` | 是否启用 WebView 平台默认右键菜单，例如复制、粘贴和页面检查相关能力。 |
| `openExternalLinksInBrowser` | `OpenExternalLinksInBrowser` | `true` | 用户点击 HTTP/HTTPS 链接时，是否交给系统默认浏览器打开；仅影响用户导航，不影响代码主动调用的 `Navigate`。 |
| `useCustomTitleBar` | `UseCustomTitleBar` | `false` | 是否让网页绘制 Windows 独立窗口标题栏，同时保留原生调整大小边框。仅支持 Windows 独立窗口，不支持嵌入式 WebView、macOS 和 Linux。 |
| `icon` | `IconPath` | 不设置 | 平台通用回退图标：Windows 需为 `.ico`；Linux 使用 GdkPixbuf 支持的图片；macOS 用于 Dock，并在 CLI 打包时用于 Finder 图标。 |
| `winIcon` | `WindowsIconPath` | 不设置 | Windows 独立窗口图标，覆盖 `icon`；建议使用 `.ico` 文件。旧配置键 `windowsIcon` 仍可读取。 |
| `linuxIcon` | `LinuxIconPath` | 不设置 | Linux 独立窗口图标，覆盖 `icon`；支持 GdkPixbuf 可加载的图片格式。 |
| `macIcon` | `MacIconPath` | 不设置 | macOS Dock 图标，覆盖 `icon`；使用 `dotnet wivaryn build` 时也用于生成 `.app` 的 Finder 图标，建议使用方形图片。 |

未在 JSON 中出现的属性会使用与 `BrowserOptions` 相同的默认值。配置加载后仍会执行类型、非空和尺寸校验；尺寸为零或负数、标题为空等无效值会阻止窗口创建。

`Width` 和 `Height` 默认为 `1024` 和 `768`，必须为正数。它们是**创建时的初始尺寸**，不是运行时尺寸绑定；当前公开 API 没有设置任意窗口宽高的方法。用户仍可使用窗口边框调整大小，支持窗口管理的 Windows 独立窗口也可以通过下面的 API 最大化、还原或发起原生调整大小操作。

Windows 程序的入口方法应标记 `[STAThread]`。完整的跨平台窗口创建示例见[浏览器窗口与消息通信](browser.md)。

## 窗口居中

Windows 独立窗口默认在首次显示前居中到鼠标所在显示器：

```csharp
using var browser = new BrowserView(new BrowserOptions
{
    Title = "居中窗口",
    Width = 1200,
    Height = 800,
    EnableDefaultContextMenu = false
});
```

此行为使用物理像素，初始尺寸最多为显示器工作区的 90%，需要支持启动居中的原生桥接库。嵌入式窗口不受影响；macOS 默认居中，Linux 的窗口位置由桌面环境决定。原先设置 `BrowserOptions.CenterOnCursorScreen` 的代码应移除该选项。

窗口创建后，也可在支持窗口管理的 Windows 独立窗口上调用 `browser.CenterOnCursorScreen()`：它居中普通状态窗口，必要时缩小尺寸以适应工作区，但不会显示或激活窗口。

## 窗口状态与显示

| 操作 | 说明 | 支持范围 |
|---|---|---|
| `Minimize()` / `Maximize()` / `Restore()` | 最小化、最大化、还原 | Windows 独立窗口 |
| `WindowState` / `WindowStateChanged` | 读取窗口状态及监听状态变化 | Windows 独立窗口 |
| `Show()` / `Hide()` / `Activate()` | 显示、隐藏、请求激活窗口 | 支持对应能力的 Windows、macOS 或 Linux 独立窗口 |
| `Close()` | 关闭窗口 | `BrowserView` |

调用前可通过 `SupportsWindowManagement` 判断是否支持 Windows 窗口管理；`SupportsWindowVisibility` 用于判断是否支持显示、隐藏、激活及关闭请求通知。可用性还取决于原生桥接版本。

例如，在 UI 线程切换最大化状态：

```csharp
if (browser.SupportsWindowManagement)
{
    if (browser.WindowState == BrowserWindowState.Maximized)
        browser.Restore();
    else
        browser.Maximize();
}
```

监听用户通过原生窗口控件发起的关闭请求，可使用 `Closing`；设置 `e.Cancel = true` 可以阻止关闭。`Close()` 和 `Dispose()` 会直接关闭，**不会触发** `Closing`。托盘应用应提供明确的退出方式，参见[托盘说明](deployment.md)。

## 自定义标题栏

`UseCustomTitleBar = true` 允许网页绘制标题栏，同时保留原生调整大小边框。该选项仅适用于 **Windows 独立窗口**；不适用于嵌入式 WebView、macOS 或 Linux。启用后，你需要在网页中提供用户可发现的最小化、最大化和关闭控件。

下面是一个完整的最小示例：在 Windows 上创建一个使用自定义标题栏的窗口。可以将它作为模板项目的 `Program.cs` 内容：

```csharp
using Wivaryn;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("自定义标题栏需要 Windows。");

        using var browser = new BrowserView(new BrowserOptions
        {
            Title = "我的应用",
            Width = 1200,
            Height = 800,
            UseCustomTitleBar = true,
            EnableDefaultContextMenu = false
        });

        browser.MessageReceived += (_, message) =>
        {
            switch (message)
            {
                case "minimize":
                    browser.Minimize();
                    break;
                case "maximize":
                    if (browser.WindowState == BrowserWindowState.Maximized)
                        browser.Restore();
                    else
                        browser.Maximize();
                    break;
                case "close":
                    browser.Close();
                    break;
                case "drag":
                    browser.BeginDrag();
                    break;
                default:
                    Console.Error.WriteLine($"未知窗口命令: {message}");
                    break;
            }
        };

        browser.NavigateToHtml("""
            <!doctype html>
            <html lang="zh-CN">
            <head>
              <meta charset="utf-8">
              <title>我的应用</title>
              <style>
                body { margin: 0; font-family: sans-serif; }
                header { display: flex; background: #e8ebf3; }
                #drag { flex: 1; padding: 12px; user-select: none; }
                button { padding: 0 16px; }
                main { padding: 24px; }
              </style>
            </head>
            <body>
              <header>
                <div id="drag">我的应用 — 拖动这里移动窗口</div>
                <button data-command="minimize" aria-label="最小化">−</button>
                <button data-command="maximize" aria-label="最大化或还原">□</button>
                <button data-command="close" aria-label="关闭">×</button>
              </header>
              <main><h1>你好，Wivaryn</h1></main>
              <script>
                const send = command => window.external.sendMessage(command);
                document.querySelectorAll('[data-command]').forEach(button => {
                  button.addEventListener('click', () => send(button.dataset.command));
                });
                let start = null;
                document.getElementById('drag').addEventListener('mousedown', event => {
                  if (event.button === 0) start = { x: event.screenX, y: event.screenY };
                });
                window.addEventListener('mousemove', event => {
                  if (!start) return;
                  if (!(event.buttons & 1)) { start = null; return; }
                  if (Math.abs(event.screenX - start.x) + Math.abs(event.screenY - start.y) < 3) return;
                  start = null;
                  send('drag');
                });
                window.addEventListener('mouseup', () => { start = null; });
                window.addEventListener('blur', () => { start = null; });
              </script>
            </body>
            </html>
            """);
        browser.Run();
    }
}
```

示例只识别明确列出的窗口命令。不要让不可信的远程网页控制窗口或其他本机功能；实际应用应验证来源及命令，并只暴露必要的操作。

### 拖动与调整大小

`BeginDrag()` 启动原生窗口移动操作，应在鼠标左键按下并**开始拖动后**调用，而不是在按下瞬间调用。上面的示例在鼠标移动超过阈值后发送 `drag` 命令。

`BeginResize(BrowserResizeEdge edge)` 可从指定边缘或角启动原生调整大小操作，例如：

```csharp
browser.BeginResize(BrowserResizeEdge.BottomRight);
```

可用值为 `Left`、`Right`、`Top`、`TopLeft`、`TopRight`、`Bottom`、`BottomLeft` 和 `BottomRight`。应在用户从相应边缘拖动时调用；最大化状态下不会调整大小。这不是设置具体宽高的 API。完整的拖动阈值、八方向缩放、标题栏双击及系统菜单实现见 [CustomWindow 示例](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/CustomWindow/index.html)。

### 窗口主题和图标

在支持窗口管理的 Windows 独立窗口上，可设置原生窗口框架和 WebView 背景：

```csharp
browser.SetWindowTheme(dark: false, backgroundRgb: 0xF7F8FA);
```

这不会自动修改网页的 CSS。`SetWindowIcon(path)` 支持 Windows 的 ICO 文件，以及 Linux 上 GdkPixbuf 支持的图片格式；Linux Wayland 程序坞还需要与 `LinuxApplicationId` 匹配的已安装 `.desktop` 条目。

macOS 可在主线程调用 `BrowserApplication.SetMacDockIcon(path)` 设置进程级 Dock 图标。`dotnet wivaryn build` 会读取 `macIcon`（或 `icon`），自动生成 Finder `.app` 图标和应用包；自定义项目请提供方形图片。手动配置应用包时，Finder 图标仍需在 `Info.plist` 中指定 `.icns` 文件。

## 完整示例

在仓库根目录运行 Windows 示例：

```powershell
dotnet run --project .\samples\CustomWindow\CustomWindow.csproj
```

其 [C# 代码](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/CustomWindow/Program.cs) 和 [HTML 页面](https://github.com/wivaryn-apps/wivaryn/blob/main/samples/CustomWindow/index.html) 展示了窗口状态同步、拖动、缩放和菜单。该示例仅展示窗口界面，不连接 AI 服务。
