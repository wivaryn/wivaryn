# 本地 Web 应用与命令

当 HTML、CSS、JavaScript 与 .NET 程序一起发布时，可用 `LocalApplication` 将前端文件注册为内存资源，并显式注册页面可以调用的 C# 命令。

> **平台限制：** `LoadApplication` 当前只支持 Windows。调用前可通过 `SupportsLocalApplications` 检查能力；macOS 和 Linux 目前不支持此功能。

## 注册前端资源

每个资源需要一个以 `/` 开头的 URL 路径、MIME 类型和内容。入口默认为 `/index.html`：

```csharp
var app = new LocalApplication.Builder()
    .AddText("/index.html", "text/html; charset=utf-8", """
        <!doctype html>
        <meta charset="utf-8">
        <h1>本地 Web 应用</h1>
        <script type="module" src="/main.js"></script>
        """)
    .AddText("/main.js", "text/javascript", """
        document.querySelector('h1').textContent = '资源已加载';
        """)
    .Build();

browser.LoadApplication(app);
```

如果入口文件不是 `/index.html`，可以在 Builder 初始化时设置 `EntryPath`。所有资源路径都必须注册，且不能包含路径遍历或空路径段。每个资源最大 8 MiB，每个应用总资源最大 32 MiB；内容类型需要是可打印 ASCII MIME 类型。

对于程序集内的 HTML/CSS/JS 文件，可以在应用启动时读取嵌入资源，再通过 `AddBytes` 注册；`AddText` 适用于文本资源。资源内容会被复制到应用资源目录中。

## 注册类型化 C# 命令

使用 `AddCommand` 为前端开放明确的命令名、参数类型、返回类型和处理函数。NativeAOT 场景需要为 JSON 类型提供源生成的元数据：

```csharp
using System.Text.Json.Serialization;

internal sealed record Greeting(string Name);
internal sealed record GreetingResult(string Text);

[JsonSerializable(typeof(Greeting))]
[JsonSerializable(typeof(GreetingResult))]
internal partial class AppJson : JsonSerializerContext;
```

注册命令：

```csharp
var app = new LocalApplication.Builder()
    .AddText("/index.html", "text/html; charset=utf-8", """
        <!doctype html><meta charset="utf-8">
        <pre id="result">加载中…</pre>
        <script type="module" src="/main.js"></script>
        """)
    .AddText("/main.js", "text/javascript", """
        const result = await wdHost.request('greet', { Name: 'Wivaryn' });
        document.getElementById('result').textContent = result.Text;
        """)
    .AddCommand("greet", AppJson.Default.Greeting, AppJson.Default.GreetingResult,
        (Greeting argument, CancellationToken cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new GreetingResult($"Hello, {argument.Name}"));
        })
    .Build();

browser.LoadApplication(app);
```

前端通过 `wdHost.request(commandName, argument)` 调用已注册命令，收到解析后的结果；命令失败时 Promise 会 reject，应在前端捕获并展示错误。

## 初始化顺序与限制

`LoadApplication` 必须在创建 `BrowserView` 后立即调用，且在任何 `Navigate` / `NavigateToHtml` 之前调用。每个 WebView 只能加载一个本地应用。

此机制的设计原则：

- 只提供已注册的静态资源，不开放任意文件系统路径或任意资源回调。
- 只有通过 `AddCommand` 注册的命令可由前端请求。
- 命令参数和结果使用明确的 JSON 类型元数据，适用于 trimming 和 NativeAOT。
- 本地应用使用隔离的应用 origin；它与普通文件 URL 或磁盘目录映射不同。

本地页面收到的命令参数仍应视为不可信输入。命令处理函数应验证业务规则、权限和参数，不要仅因为请求来自本地页面就信任数据。

