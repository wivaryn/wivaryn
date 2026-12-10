# 浏览器窗口与消息通信

`BrowserView` 是 Wivaryn 的主要类型。默认构造会创建一个独立原生窗口，并在其中承载操作系统提供的 WebView。

## 创建窗口并导航

```csharp
using Wivaryn;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var browser = new BrowserView(new BrowserOptions
        {
            Title = "My Web App",
            Width = 1200,
            Height = 800,
            EnableDeveloperTools = true
        });

        browser.Navigate("https://example.com");
        browser.Run();
    }
}
```

Windows 程序入口需要 `[STAThread]`。`Run()` 在创建 `BrowserView` 的线程上运行事件循环，直到窗口关闭。使用 `using` 可确保窗口和相关原生资源得到释放。

### `BrowserOptions` 常用选项

| 属性 | 默认值 | 说明 |
|---|---:|---|
| `Title` | `Wivaryn` | 原生窗口标题 |
| `Width` / `Height` | 1024 / 768 | 初始窗口尺寸，必须为正数 |
| `EnableDeveloperTools` | `false` | 是否启用 WebView 开发者工具 |
| `EnableDefaultContextMenu` | `true` | 是否启用默认右键菜单 |
| `OpenExternalLinksInBrowser` | `true` | 用户点击的 HTTP/HTTPS 链接是否交给系统默认浏览器 |
| `UserDataDirectory` | 每用户本地目录 | WebView 用户数据目录；Windows WebView2 需要可写 |

`OpenExternalLinksInBrowser` 只影响用户点击的 HTTP/HTTPS 链接，不影响程序主动调用 `Navigate`。`LoadApplication` 加载的本地应用仍受其自身导航策略约束。

## 加载内容

### 导航到 URL

```csharp
browser.Navigate("https://example.com");
```

`Navigate` 要求绝对 URL。对于任意远程网页，页面可访问互联网，行为由页面本身和 WebView 决定。

### 加载内存中的 HTML

```csharp
browser.NavigateToHtml("""
    <!doctype html>
    <html lang="zh-CN">
    <meta charset="utf-8">
    <title>My app</title>
    <h1>你好，Wivaryn</h1>
    </html>
    """);
```

这是直接加载 HTML 字符串的简便方式。若应用包含多个本地文件，建议使用有资源目录和显式命令白名单的 [`LocalApplication`](local-app.md)，而不要把前端文件拼成一个超长字符串。

## JavaScript 与 C# 双向通信

前端可以通过 `window.external.sendMessage` 向 .NET 发送字符串。C# 通过 `MessageReceived` 接收；发送回网页时，C# 调用 `SendMessage`，网页通过 `message` 事件接收。

```csharp
browser.MessageReceived += (_, message) =>
{
    Console.WriteLine($"JavaScript: {message}");
    browser.SendMessage($"C#: {message}");
};

browser.NavigateToHtml("""
    <!doctype html>
    <meta charset="utf-8">
    <button id="send">发送消息</button>
    <pre id="result"></pre>
    <script>
      document.getElementById('send').addEventListener('click', () => {
        window.external.sendMessage('你好，C#');
      });
      window.addEventListener('message', event => {
        document.getElementById('result').textContent = event.data;
      });
    </script>
    """);

browser.Run();
```

桥接接口传递的是字符串。需要传递对象时，建议在 JavaScript 端使用 `JSON.stringify`，在 C# 端解析 JSON；返回网页时同样约定清晰的 JSON 格式。

如需在导航完成后执行脚本，可订阅 `NavigationCompleted` 并调用 `ExecuteJavaScript`。不要在页面尚未完成导航时假设页面 DOM 已经存在。

## 线程与事件循环

`BrowserView` 的大多数操作必须在创建它的线程调用，包括导航、脚本执行和窗口操作。后台线程不能直接调用这些 UI 操作。

- `SendMessage`：在创建线程立即向页面派发 `message` 事件。
- `PostMessage`：可从任意线程排队发送消息，由 UI 事件循环执行。
- `InvokeAsync`：将任意操作排队到创建线程。
- `SendMessageAsync`：排队发送；任务完成表示消息已提交到 UI 线程，不表示 JavaScript 已处理。
- `ProcessEvents`：嵌入式 WebView 的宿主应定期在创建线程调用；独立窗口使用 `Run()`。

示例：

```csharp
await browser.SendMessageAsync("后台任务已完成");
```

在独立线程上调用 `SendMessageAsync` 没有问题；但同步调用 `SendMessage` 仍要求处于拥有该 WebView 的线程。

## 错误与生命周期

可按需要订阅以下事件：

- `NavigationCompleted`：导航完成。
- `MessageReceived`：网页发送了消息。
- `Error`：WebView 或脚本执行错误。
- `PolicyDenied`：导航策略拒绝了请求。
- `ProcessFailed`：WebView 进程异常。
- `Closed`：窗口已关闭。

应在事件处理器中记录错误或执行明确的恢复流程，不要默默忽略。调用 `Close()` 会关闭窗口；调用 `Dispose()` 会销毁对象和原生资源。

## 窗口嵌入与平台限定

`BrowserView.CreateEmbedded(parentHandle, options)` 可将 WebView 创建为现有原生窗口的子窗口。嵌入模式由宿主负责消息循环，并定期调用 `ProcessEvents()`；它不能调用独立窗口的 `Run()`。

自定义标题栏、窗口状态管理、拖拽/缩放等原生窗口 API 目前要求独立 Windows 窗口。调用平台限定 API 前，可以通过 `SupportsWindowManagement` 等能力属性判断支持情况。具体用法见[窗口大小与自定义标题栏](window.md)。
