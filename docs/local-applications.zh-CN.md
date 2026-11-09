# 本地应用资源与命令

## 定位与平台

这是一条独立于普通字符串消息的应用路径：由宿主提供不可变内存资源和显式命令白名单，浏览器不打开本地 HTTP 端口，也不向页面开放任意 .NET 方法或磁盘目录。

当前只支持 **Windows / WebView2**。可通过 `BrowserView.SupportsLocalApplications` 查询；macOS/Linux 调用 `LoadApplication` 会抛出 `PlatformNotSupportedException`，不会退化为没有授权保护的普通 HTML 加载。

当前托管程序集需要 **原生 ABI 4**。使用 [Windows 构建脚本](../scripts/build-native.ps1) 重建并与托管程序集一起更新。脚本沿用项目固定的 WebView2 SDK，检测 Visual Studio C++ 工具链；支持 `-Architecture x64`、`arm64`、`x86`。本轮只验证 x64。

## 使用

完整可运行示例：[LocalApp](../samples/LocalApp/Program.cs)，默认支持 NativeAOT。

```csharp
using System.Text.Json.Serialization;
using WPFDevelopers.WebBrowser;

internal sealed record Input(string Name);
internal sealed record Output(string Text);

[JsonSerializable(typeof(Input))]
[JsonSerializable(typeof(Output))]
internal partial class CommandsJson : JsonSerializerContext;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var application = new LocalApplication.Builder()
            .AddText("/index.html", "text/html; charset=utf-8",
                """<h1 id="result">Loading</h1><script type="module" src="/main.js"></script>""")
            .AddText("/main.js", "text/javascript", """
                const result = await wdHost.request('greet', {Name:'World'});
                document.getElementById('result').textContent = result.Text;
                """)
            .AddCommand("greet", CommandsJson.Default.Input, CommandsJson.Default.Output,
                (input, token) =>
                {
                    token.ThrowIfCancellationRequested();
                    return Task.FromResult(new Output($"Hello, {input.Name}"));
                })
            .Build();

        using var browser = new BrowserView();
        browser.LoadApplication(application);
        BrowserApplication.Run();
    }
}
```

`LoadApplication` 必须在创建后立即调用，早于任何导航或原生事件泵；只能配置一次。运行后可 `ReloadApplication()` 或导航到同一应用 origin 下的其他已登记页面；不能切换成远程 URL 或 HTML。`ApplicationUri` 提供入口地址，不是外部 HTTP 服务。

Avalonia 控件也提供 `LoadApplication`，必须在挂载前调用，不能与 `Source` / `NavigateToHtml` 混用。卸载释放、重新挂载时会创建新的浏览器与 origin，并重新加载同一个不可变目录。适配控件的操作仍限宿主 UI 线程。

## 资源契约

- `Builder` 登记资产，`Build` 生成快照；字节数组会复制。路径只接受绝对 ASCII 路径中的字母、数字、`/ . - _`，拒绝百分号、反斜杠、空段和 `.` / `..` 段。目录不映射到文件系统。
- 每项资源最多 8 MiB，整个目录最多 32 MiB；入口默认为 `/index.html`，必须存在。
- 每个浏览器使用独立的 `https://wd-<随机标识>.localhost/` origin；资源由 WebView2 请求拦截器返回。该标识用于隔离实例，不是密码或授权令牌。
- 仅支持 GET / HEAD；不存在返回 404，其他方法返回 405，非应用来源的网络资源返回 403。query/fragment 不参与目录查找，路径区分大小写；不会对未知路径执行 SPA 回退或读取磁盘。
- 返回显式 MIME、Content-Length、`no-store`、`nosniff` 与固定 CSP。CSP 允许本应用的外部脚本、样式、图片和连接，拒绝内联脚本、`eval`、子框架、对象、表单及外部资源。HTML 中请引用单独登记的 JS/CSS。
- 尚不提供 Range、自定义 CSP、目录挂载和任意资源回调。页面资源无需释放到磁盘，但 WebView 用户配置目录仍可能持久化；这不是无磁盘或隐私模式。

## 命令契约与信任边界

- 命令名称为 1–64 个 ASCII 字母、数字、`.`、`-` 或 `_`；只能调用显式 `AddCommand` 的处理器，不做反射扫描。
- 输入与输出必须提供 `JsonTypeInfo<T>`，建议使用源码生成上下文。JSON 属性命名遵循该元数据；示例使用 `Name` / `Text`，并非自动转换为小写。
- 原生接收点校验 WebView2 提供的**顶层消息来源 URL**，不信任页面自报的 origin。普通 `MessageReceived` 不具有此保证，不要将它另行映射成特权接口。
- 允许导航时，原生层先撤销旧文档授权、增加文档代次；新内容进入加载阶段后才接受命令。待处理队列和结果携带代次，旧文档请求不会被交给新页面；回复还携带页面请求标识。
- 页面通过 `wdHost.request(name, argument)` 获得 Promise；C# 处理器在后台线程运行。需要 UI 操作时使用 `BrowserView.InvokeAsync`，不要直接操作线程绑定的对象。
- 每个文档最多 32 个未完成请求、4096 个不同请求标识；超额返回明确错误。UTF-8 请求最多 64 KiB，序列化结果信封最多 64 KiB；处理器仍需限制自己的内存和计算量。
- 页面与宿主均使用 30 秒请求期限。导航、关闭、页面取消和期限到达会取消请求；处理器必须协作检查 `CancellationToken`。取消不会强行终止不配合的 .NET 代码，也不能撤销已发生的文件写入或进程操作。
- 页面可传 `{signal: abortController.signal}`；取消后 Promise 以 `AbortError` 拒绝，宿主收到取消请求。已完成的请求与取消竞争时，以先完成的结果为准。
- 未注册命令返回 `command_not_registered`，参数反序列化失败返回 `invalid_argument`，处理器异常返回 `command_failed`，超额返回 `busy` / `document_request_limit` / `result_too_large`。宿主取消或超时返回 `canceled_or_timed_out`；页面自身计时到期为 `timed_out`。
- 原始处理器异常通过 `ApplicationCommandFailed` 提供给宿主；未订阅时走 `Error`，均未订阅则抛出。页面只收到稳定错误码，不包含原始异常栈。无效协议和过大的请求作为协议错误显式失败，不保证返回业务响应。

本地页面可信并不等于任意参数可信。文件、终端、网络、模型与系统资源访问必须由处理器继续校验；这不是进程沙箱，也未提供细粒度文件 scope 或自动授权 UI。流式回复与通用脚本表达式求值仍未实现。

## P2 固定策略与故障事件

在本地应用模式中：

| 操作 | 当前策略 |
|---|---|
| 跳出应用 origin 的顶层导航 | 在原生 NavigationStarting 中取消 |
| 子框架导航 | 取消，并由 CSP 拒绝 frame |
| 新窗口/弹窗 | 标为已处理，不创建窗口 |
| 下载 | 原生 DownloadStarting 直接取消，不保存文件 |
| 浏览器权限请求 | 拒绝，不自动映射为宿主命令权限 |
| 文本选择与整页全选 | 展示文本可拖选复制；非输入区 Ctrl+A / Command+A 被阻止，输入框、文本域、可编辑区域保留选择及全选 |
| 引擎进程故障 | 撤销文档授权并发送 `ProcessFailed`，不自动重试 |

策略拒绝可订阅 `PolicyDenied`；`ProcessFailed` 未订阅则走 `Error`，均未订阅则抛出。`ReloadApplication` 是调用方显式恢复入口，不承诺所有引擎故障都可通过重载恢复；某些故障需要释放并重新创建浏览器。本轮没有执行进程崩溃注入验证。

这些是固定拒绝策略，不是下载管理器、弹窗管理器或可配置权限系统。普通浏览模式不套用此本地应用策略。平台安装包、签名、公证和自动更新仍在后续路线内。

选择策略适用于**所有浏览模式**，在各平台原生后端的文档初始化路径注入，覆盖 URL、`file:`、HTML 和本地应用，而非只在 `LoadApplication` 时启用。展示文本默认可拖选复制，不再设置全局 `user-select:none` 或清理正文选区。非输入区域拦截整页全选快捷键；以 document/body/html 为目标的 `selectstart` 被取消，以阻止引擎默认的整页全选。按钮、导航及 `data-wd-no-select` 区域禁止发起选择，其他界面外壳由页面 CSS 禁选。输入控件与可编辑元素按事件实际目标判断（包括开放 Shadow DOM）。不会拦截复制快捷键或禁止脚本主动操作 Selection API；这不是防复制或数据保护措施。

此行为变更需要重新构建、部署原生桥接库并重启应用。将桥接库内嵌在 EXE 中的宿主需要重新构建或发布 EXE；只替换托管 Core 程序集不会更新 EXE 内的旧桥接库。macOS/Linux 已接入共用脚本，但仍未在目标系统实测。

## 验证

```powershell
.\scripts\build-native.ps1
$env:WB_NATIVE_TESTS = '1'
dotnet test .\tests\WPFDevelopers.WebBrowser.Tests -c Release
dotnet publish .\samples\LocalApp\LocalApp.csproj -c Release -r win-x64 -o .\artifacts\publish\localapp-win-x64
.\artifacts\publish\localapp-win-x64\LocalApp.exe --smoke-test
dotnet run --project .\samples\AvaloniaDemo\AvaloniaDemo.csproj -c Release -- --local-app-smoke-test
```

测试需要交互桌面与 WebView2 Runtime。详细覆盖见 [协议测试](../tests/WPFDevelopers.WebBrowser.Tests/LocalApplicationTests.cs) 和 [实际引擎测试](../tests/WPFDevelopers.WebBrowser.Tests/NativeApplicationTests.cs)。NativeAOT 示例输出 `local-application-aot-ok` 并以 0 退出才算通过。

本阶段 Windows x64 验证：完整测试 71 项通过、0 失败、0 跳过，包含实测 30 秒期限。LocalApp 和原 Standalone 的 NativeAOT 冒烟、Avalonia 本地应用嵌入冒烟均以 0 退出。仓库外项目仅通过 Core 1.2.0 NuGet 包也完成了内存资源及类型化命令往返，无需依赖仓库的原生复制规则。预览版 Visual Studio 的 NativeAOT 工具链定位方式见 [README](../README.md)。

最新区域化选择策略的定向 `NativeApplicationTests`：9 项通过、0 失败、0 跳过。真实 WebView2 测试覆盖 HTML、本地文件和隔离应用页面，验证浏览器 `selectAll` 命令不选中整页、展示文本范围不被清理、按钮和导航事件被拦截，以及输入框、文本域及可编辑区域的选择仍保留；覆盖动态元素、`contenteditable="false"` 和开放 Shadow DOM，但不代替人工鼠标拖选测试。

前一版全局禁选策略的完整测试回归为 74 项通过、0 失败、0 跳过；该结果不代表其交互设计正确，最新区域化行为以上述定向测试为准。
