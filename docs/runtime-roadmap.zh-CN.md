# 运行时与改造路线

项目以 C#、NativeAOT、系统 WebView 和可嵌入宿主为中心，保留自己的 API、C ABI 和原生后端，不以兼容其他宿主框架 API 为目标。

## P0 运行基础

### 已落地

- [BrowserApplication](../src/WPFDevelopers.WebBrowser.Core/BrowserApplication.cs) 统一管理同一 UI 线程的窗口、托盘及事件派发。
- `BrowserApplication.Run` 在所有窗口关闭且托盘全部释放时返回；`Exit` 只退出当前循环，不转移对象所有权。
- 原有实例 `Run` 保留以该实例为准的退出条件，但使用统一派发，不再遗漏其他窗口的托管通知。
- 注册表使用线程局部状态。禁止嵌套运行循环；嵌入控件继续复用宿主事件循环，不允许独立循环抢占。
- [BrowserView](../src/WPFDevelopers.WebBrowser.Core/BrowserView.cs) 新增 `InvokeAsync` 与 `SendMessageAsync`；任何线程可提交，所属 UI 线程执行。原有 `PostMessage` 复用同一队列。
- [UiWorkQueue](../src/WPFDevelopers.WebBrowser.Core/UiWorkQueue.cs) 提供先进先出、执行结果和异常回传，取消会移除尚未开始的任务。取消已开始任务不会中断 UI 回调。
- 无论通过 API 关闭、原生窗口关闭或释放，尚未开始的可等待工作都会失败，未来提交也不会无限等待。
- 每个实例每轮分别派发最多 128 项原生通知和 128 项 UI 工作；持续提交不会无限占用一次派发。
- [Avalonia 适配](../src/WPFDevelopers.WebBrowser.Avalonia/WebBrowser.cs) 沿用宿主定时派发，并增加 `SendMessageAsync` 转发。访问适配控件本身仍限 Avalonia UI 线程；后台调用者应使用宿主 Dispatcher，不直接从后台取得控件内部实例。
- [独立示例](../samples/Standalone/Program.cs) 使用统一运行入口；冒烟模式通过后台任务提交消息，验证可等待调度的 NativeAOT 路径。

### 使用契约

1. 在 STA / 平台主线程同步创建窗口，在同一线程运行事件泵和释放；后台任务只排队工作。
2. `InvokeAsync` 即使从所属线程调用也排队，不内联执行。禁止在该 UI 线程用 `.Wait()` / `.Result` 等同步等待，否则会阻止自己的任务执行。
3. 异步回调请在后台处理，使用 `InvokeAsync` 提交短小的同步 UI 操作；不要传入 `async void` 委托，Task 只跟踪同步 Action 的完成和异常。
4. `SendMessageAsync` 只保证向引擎提交脚本，不保证页面接收或 JavaScript 成功执行。业务回执需要后续请求/响应协议。
5. `PostMessage` 没有完成回执。入队后的执行异常由宿主派发入口抛出；关闭时丢弃未执行消息。需要知道是否被执行时，使用 `SendMessageAsync`。
6. 同一 UI 线程的任一 `ProcessEvents` 入口现在会派发该线程的全部登记对象。回调可能关闭、释放或创建其他对象；派发使用注册表快照并检查对象是否仍登记。
7. 取消 `Run` 或调用 `Exit` 不会自动释放窗口，也不取消它们的队列。调用方可恢复运行，或通过 `using` / `Dispose` 结束对象并使待处理工作失败。
8. 窗口关闭后不会重新开放队列；关闭前已开始的 Action 可以正常结束，尚未开始的工作失败。错误原因以首次关闭/释放为准。

### 尚未完成的 P0

- **主动唤醒：**跨线程入队尚未主动唤醒平台事件泵；Windows/macOS 沿用现有约 16ms 等待，Linux 沿用短周期泵。嵌入场景依赖宿主定时派发。后续需要按平台实现并验证，不宣称已经零轮询。
- **队列容量及背压：**本轮只限制每轮处理预算，不设置容量上限；生产者需节流。容量、拒绝或等待策略需要在后续实现前确定。
- **来源与导航策略：**Windows 本地应用模式现已在原生层限定顶层来源、撤销旧文档并拒绝外部导航；普通字符串消息事件仍无可信来源上下文。通用及跨平台策略仍未完成，不要把普通消息直接映射为文件、进程或终端权限。
- **平台验证：**本轮 Windows 验证不能替代 macOS/Linux 原生编译、AOT 发布、实际桌面运行和关闭测试。

## 后续阶段与依赖

| 阶段 | 目标 | 验收边界 |
|---|---|---|
| P0 后续 | 平台主动唤醒、队列背压、取消与退出压力测试 | 空闲时后台提交可唤醒所属循环；关闭/取消竞争不造成悬挂或跨线程调用；明确容量策略 |
| P0 来源策略 | 原生消息来源、frame、文档身份、导航及新窗口策略 | 来源不能由页面自报；导航后旧授权和请求失效；取消导航在引擎要求的决策时点完成 |
| P0 平台验证 | 三平台构建及实机验证 | 原生编译、托管测试、AOT 发布、消息往返、关闭/释放均在对应系统执行 |
| P1 资源层 | 应用资源请求/响应、内嵌资源或受约束目录 | MIME、CSP、SPA 路由、资源失败、目录边界及平台 origin 行为均可测试 |
| P1 IPC | 显式命令注册、请求标识、类型化 JSON、错误、超时、取消、流式回传 | AOT/裁剪后仍工作；授权发生在处理器执行前；导航或关闭后不回传到错误文档 |
| P2 引擎事件 | 下载、新窗口、浏览器权限、进程终止及恢复 | 平台能力清晰；不支持项明确报错，浏览器权限与宿主命令权限分离 |
| P2 交付 | 安装包、Runtime 检测、签名与目标平台依赖诊断 | Windows 安装与签名、macOS 应用包与公证、Linux 安装和依赖可复现 |

来源策略必须先于文件、进程等特权工具接入；类型化 IPC 依赖可靠调度和可信来源。资源层可在基础契约确定后并行推进，平台验证贯穿所有阶段。以上规划不代表 API 已冻结或功能已实现。

## P0 测试入口

- [队列单元测试](../tests/WPFDevelopers.WebBrowser.Tests/UiWorkQueueTests.cs)：不需要原生引擎。
- [Windows 生命周期测试](../tests/WPFDevelopers.WebBrowser.Tests/NativeLifecycleTests.cs)：使用真实窗口，需要 `WB_NATIVE_TESTS=1` 和交互桌面。
- [托盘测试](../tests/WPFDevelopers.WebBrowser.Tests/NativeTrayTests.cs)：验证同一循环的窗口关闭与托盘保活。
- 独立示例接受 `--smoke-test`，验证统一事件循环、后台消息调度和真实页面往返。

P0 当时未修改原生 ABI；后续本地应用阶段已升级为 ABI 3，本次增加默认右键菜单配置后升级为 ABI 4。当前托管包必须搭配 ABI 4 桥接库。

### P0 阶段验证记录

2026-10-30，Windows x64：

- 启用 `WB_NATIVE_TESTS=1` 的完整测试项目：49 项通过、0 失败、0 跳过。
- Avalonia 示例 Release 构建：0 警告、0 错误；实际嵌入冒烟退出码 0。
- 独立示例 NativeAOT 发布通过；后台 `SendMessageAsync` 经统一循环完成真实页面全字符往返，输出 `native-aot-ok`，退出码 0。
- 整个解决方案构建被现有缺失的 `samples/wd-code/wd-code.csproj` 引用阻塞，本轮改用受影响项目验证；未修改该无关引用。
- macOS/Linux 本轮未验证；原生桥接未改动，本轮没有重新编译原生库。

## P1 / P2：Windows 本地应用阶段

使用 [LocalApplication](../src/WPFDevelopers.WebBrowser.Core/LocalApplication.cs) 的资源与命令目录，以及 [Windows 本地后端](../native/application_windows.cpp) 的固定策略。详细契约见 [本地应用资源与命令](local-applications.zh-CN.md)。

| 范围 | 已实现 | 尚未实现 |
|---|---|---|
| P1 资源层 | 不可变内存目录、随机独立 origin、GET/HEAD、MIME/CSP、安全响应头、明确 403/404/405、二进制和 ES modules | SPA 回退、Range、目录映射、通用异步资源处理器；macOS/Linux 对应实现 |
| P1 命令 | 显式类型/处理器注册、请求标识、成功/错误、30 秒期限、AbortSignal、导航代次失效、关闭取消 | 流式结果、细粒度资源 scope、远程来源授权、通用脚本表达式结果 |
| P2 策略与事件 | 本地模式拒绝远程导航/子框架/弹窗/下载/浏览器权限；策略事件、进程故障通知、显式重载 | 用户可配置授权、下载保存/进度、多窗口创建、自动恢复；进程崩溃注入实测 |
| P2 交付基础 | 1.2.0 / ABI 3 明确配套检查、Windows 原生构建脚本、独立 NativeAOT 应用示例 | 安装包、代码签名、公证、自动更新、三平台实机发布验证 |

该阶段没有复制其他宿主框架的源码或 API。固定策略只约束本地应用模式，不改变普通浏览模式的导航用途；用户注册的 C# 处理器仍需自行校验业务输入与系统资源权限，不应把“可信应用页面”当成无需权限设计。

新增示例：[LocalApp](../samples/LocalApp/Program.cs)。新增测试：[资源及协议单元测试](../tests/WPFDevelopers.WebBrowser.Tests/LocalApplicationTests.cs)、[真实引擎应用测试](../tests/WPFDevelopers.WebBrowser.Tests/NativeApplicationTests.cs)。主动唤醒与通用队列背压仍按 P0 后续条目推进，不因命令协议具备并发限制而宣称已完成。

### 本阶段验证记录

Windows x64、1.2.0 / ABI 3：

- Windows 原生构建脚本执行成功，重建当前桥接库。
- 启用 `WB_NATIVE_TESTS=1` 的完整测试项目：71 项通过、0 失败、0 跳过；包含真实 30 秒期限、AbortSignal、导航后旧请求取消、下载取消和定位权限拒绝。
- LocalApp NativeAOT 发布及真实页面命令往返成功，输出 `local-application-aot-ok`，退出码 0；原 Standalone NativeAOT 全字符消息往返也通过。
- Avalonia 示例 Release 构建 0 警告、0 错误；普通、本地命令、普通模式加托盘三种实际桌面冒烟均以 0 退出。
- Core / Avalonia 1.2.0 包生成成功；仓库外新建控制台项目仅引用 Core NuGet 包，原生资产自动解析，本地资源和显式命令往返成功，输出 `nuget-local-app-ok`。
- 整个解决方案仍被前述缺失项目引用阻塞；macOS/Linux、安全策略的进程崩溃注入、安装包签名及独立托盘 AOT 重新发布未计作本阶段验证通过。
