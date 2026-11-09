using System.Text.Json;
using Xunit;

namespace WPFDevelopers.WebBrowser.Tests;

public sealed class NativeApplicationTests
{
    [NativeFact]
    public void ApplicationBlocksSelectAllButPreservesTextSelection() =>
        VerifySelectionPolicy(localApplication: true);

    [NativeFact]
    public void HtmlBrowsingBlocksSelectAllButPreservesTextSelection() =>
        VerifySelectionPolicy(localApplication: false);

    [NativeFact]
    public void FileBrowsingBlocksSelectAllButPreservesTextSelection() =>
        VerifySelectionPolicy(localApplication: false, fileNavigation: true);

    private static void VerifySelectionPolicy(bool localApplication, bool fileNavigation = false) => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        string? result = null;
        view.MessageReceived += (_, message) => { result = message; view.Close(); };
        const string script = """
            (async () => { try {
              const check = (condition, name) => { if (!condition) throw new Error(name); };
              const nextSelection = () => new Promise(resolve => setTimeout(resolve, 50));
              const body = document.body;
              body.innerHTML = '<p>Body text</p><input value="input text">' +
                '<textarea>textarea text</textarea><div contenteditable="true">' +
                '<span id="editable">Editable text</span>' +
                '<span id="readonly" contenteditable="false">Read only</span></div>';
              const input = document.querySelector('input');
              const textarea = document.querySelector('textarea');
              const editable = document.getElementById('editable');
              const readonly = document.getElementById('readonly');
              const shadow = body.appendChild(document.createElement('div')).attachShadow({mode:'open'});
              shadow.innerHTML = '<input value="shadow text"><span>Shadow body</span>';
              const selectionAllowed = target => target.dispatchEvent(
                new Event('selectstart', {bubbles:true, cancelable:true, composed:true}));
              const keyAllowed = (target, modifiers) => target.dispatchEvent(
                new KeyboardEvent('keydown', {
                  key:'a', bubbles:true, cancelable:true, composed:true, ...modifiers
                }));
              for (const target of [body, document.querySelector('p'), readonly, shadow.querySelector('span')]) {
                check(selectionAllowed(target) === (target !== body), 'text selectstart');
                check(!keyAllowed(target, {ctrlKey:true}), 'body Ctrl+A');
                check(!keyAllowed(target, {metaKey:true}), 'body Meta+A');
                check(keyAllowed(target, {ctrlKey:true, altKey:true}), 'Alt modifier');
              }
              input.blur();
              document.execCommand('selectAll');
              await nextSelection();
              check(getSelection().toString() === '', 'browser selectAll command selected body');
              for (const tag of ['button', 'nav']) {
                const chrome = body.appendChild(document.createElement(tag));
                chrome.textContent = 'UI control';
                check(!selectionAllowed(chrome), 'UI selection');
              }
              const output = document.querySelector('p');
              check(getComputedStyle(output).userSelect !== 'none', 'output CSS blocks selection');
              const outputRange = document.createRange();
              outputRange.selectNodeContents(output);
              getSelection().removeAllRanges();
              getSelection().addRange(outputRange);
              await nextSelection();
              check(getSelection().toString() === 'Body text', 'output selection was cleared');
              getSelection().removeAllRanges();
              for (const target of [input, textarea, editable, shadow.querySelector('input')]) {
                check(selectionAllowed(target), 'editable selectstart');
                check(keyAllowed(target, {ctrlKey:true}), 'editable Ctrl+A');
                check(keyAllowed(target, {metaKey:true}), 'editable Meta+A');
              }
              for (const target of [input, textarea, shadow.querySelector('input')]) {
                target.focus();
                target.select();
                await nextSelection();
                check(target.selectionStart === 0 && target.selectionEnd === target.value.length,
                  'input selection range');
              }
              const range = document.createRange();
              range.selectNodeContents(editable);
              const selection = getSelection();
              selection.removeAllRanges();
              selection.addRange(range);
              await nextSelection();
              check(selection.toString() === 'Editable text', 'contenteditable selection range');
              window.external.sendMessage('selection-ok');
            } catch(error) { window.external.sendMessage('FAIL: ' + error.message); } })();
            """;
        string? temporary = null;
        try
        {
            if (localApplication)
                view.LoadApplication(new LocalApplication.Builder()
                    .AddText("/index.html", "text/html", """<!doctype html><body><script src="/selection.js"></script>""")
                    .AddText("/selection.js", "text/javascript", script)
                    .Build());
            else if (fileNavigation)
            {
                temporary = Path.Combine(Path.GetTempPath(), $"wd-selection-{Guid.NewGuid():N}.html");
                File.WriteAllText(temporary, "<!doctype html><body><script>" + script + "</script>");
                view.Navigate(new Uri(temporary).AbsoluteUri);
            }
            else
                view.NavigateToHtml("<!doctype html><body><script>" + script + "</script>");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            view.Run(timeout.Token);
            Assert.Equal("selection-ok", result);
        }
        finally
        {
            if (temporary is not null) File.Delete(temporary);
        }
    });

    [NativeFact]
    public void PageAbortCancelsTheRegisteredHandler() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool pageCanceled = false;
        Task? abortSubmission = null;
        view.MessageReceived += (_, message) =>
        {
            if (message == "abort-ready")
            {
                abortSubmission = Task.Run(async () =>
                {
                    await started.Task;
                    await view.InvokeAsync(() => view.ExecuteJavaScript("controller.abort();"));
                });
            }
            if (message == "AbortError")
            {
                pageCanceled = true;
                // Keep pumping until the native cancellation message reaches the handler.
            }
        };
        view.LoadApplication(new LocalApplication.Builder()
            .AddText("/index.html", "text/html", """<script src="/abort.js"></script>""")
            .AddText("/abort.js", "text/javascript", """
                window.controller = new AbortController();
                wdHost.request('slow','x',{signal:controller.signal})
                  .catch(error => window.external.sendMessage(error.name));
                window.external.sendMessage('abort-ready');
                """)
            .AddCommand("slow", BridgeJsonContext.Default.String, BridgeJsonContext.Default.String,
                async (_, token) =>
                {
                    started.SetResult();
                    try { await Task.Delay(Timeout.Infinite, token); }
                    finally { canceled.TrySetResult(); }
                    return "never";
                }).Build());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!pageCanceled || !canceled.Task.IsCompleted)
        {
            timeout.Token.ThrowIfCancellationRequested();
            Assert.Equal(1, NativeMethods.Poll(0, 1));
            view.ProcessEvents();
        }
        Assert.NotNull(abortSubmission);
        abortSubmission.GetAwaiter().GetResult();
        view.Close();
        Assert.True(pageCanceled);
    });

    [NativeFact]
    public void ApplicationPolicyCancelsDownloadsAndDeniesGeolocation() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        var denied = new HashSet<string>();
        bool locationDenied = false;
        view.MessageReceived += (_, message) => locationDenied |= message == "location-denied";
        view.PolicyDenied += (_, policy) => denied.Add(policy.Split(':')[0]);
        view.LoadApplication(new LocalApplication.Builder()
            .AddText("/index.html", "text/html", """<script src="/requests.js"></script>""")
            .AddText("/requests.js", "text/javascript", """
                navigator.geolocation.getCurrentPosition(
                  () => window.external.sendMessage('location-allowed'),
                  () => window.external.sendMessage('location-denied'));
                const link = document.createElement('a');
                link.href='/download.bin'; link.download='wd-policy-test.bin';
                link.click();
                """)
            .AddBytes("/download.bin", "application/octet-stream", [1, 2, 3])
            .Build());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!denied.Contains("download") || !denied.Contains("permission") || !locationDenied)
        {
            timeout.Token.ThrowIfCancellationRequested();
            Assert.Equal(1, NativeMethods.Poll(0, 1));
            view.ProcessEvents();
        }
        view.Close();
        Assert.Contains("download", denied);
        Assert.Contains("permission", denied);
        Assert.True(locationDenied);
    });

    [NativeFact]
    public void ResourcesCspAndTypedCommandsWorkWithoutHttpServer() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        string? result = null;
        view.MessageReceived += (_, message) => { result = message; view.Close(); };
        var app = new LocalApplication.Builder()
            .AddText("/index.html", "text/html; charset=utf-8", """
                <!doctype html><meta charset="utf-8">
                <script>window.inlineRan = true;</script>
                <script type="module" src="/main.js"></script>
                """)
            .AddText("/main.js", "text/javascript", """
                import { value } from '/module.js';
                try {
                  const binary = new Uint8Array(await (await fetch('/bytes.bin')).arrayBuffer());
                  const missing = await fetch('/missing');
                  const method = await fetch('/bytes.bin', {method:'POST'});
                  const csp = (await fetch('/index.html')).headers.get('Content-Security-Policy');
                  const head = await fetch('/bytes.bin', {method:'HEAD'});
                  let unknown;
                  try { await wdHost.request('notRegistered', 'x'); } catch(e) { unknown=e.message; }
                  const echoed = await wdHost.request('echo', value);
                  window.external.sendMessage(JSON.stringify({
                    binary:Array.from(binary), missing:missing.status, method:method.status,
                    csp, inlineRan:!!window.inlineRan, head:await head.text(), unknown, echoed
                  }));
                } catch(e) { window.external.sendMessage('FAIL: ' + e.stack); }
                """)
            .AddText("/module.js", "text/javascript", "export const value = 'quotes\\\"\\\\\\n\\u4e2d\\u0000';")
            .AddBytes("/bytes.bin", "application/octet-stream", [0, 128, 255])
            .AddCommand("echo", BridgeJsonContext.Default.String, BridgeJsonContext.Default.String,
                (text, _) => Task.FromResult(text))
            .Build();
        view.LoadApplication(app);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        view.Run(timeout.Token);
        Assert.NotNull(result);
        Assert.DoesNotContain("FAIL:", result);
        using var json = JsonDocument.Parse(result);
        var root = json.RootElement;
        Assert.Equal([0, 128, 255], root.GetProperty("binary").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Equal(404, root.GetProperty("missing").GetInt32());
        Assert.Equal(405, root.GetProperty("method").GetInt32());
        Assert.Contains("script-src 'self'", root.GetProperty("csp").GetString());
        Assert.False(root.GetProperty("inlineRan").GetBoolean());
        Assert.Equal("", root.GetProperty("head").GetString());
        Assert.Equal("command_not_registered", root.GetProperty("unknown").GetString());
        Assert.Equal("quotes\"\\\n\u4e2d\0", root.GetProperty("echoed").GetString());
    });

    [NativeFact]
    public void LocalPolicyBlocksRemoteNavigationAndPopups() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        var denied = new HashSet<string>();
        int commandCalls = 0;
        view.PolicyDenied += (_, policy) =>
        {
            denied.Add(policy.Split(':')[0]);
            if (denied.Contains("navigation") && denied.Contains("new_window"))
                view.Close();
        };
        view.LoadApplication(new LocalApplication.Builder()
            .AddText("/index.html", "text/html", """<script src="/policy.js"></script>""")
            .AddText("/policy.js", "text/javascript", """
                window.open('https://example.invalid/');
                location.href = 'https://example.invalid/';
                """)
            .AddCommand("echo", BridgeJsonContext.Default.String, BridgeJsonContext.Default.String,
                (text, _) => { commandCalls++; return Task.FromResult(text); })
            .Build());
        Assert.Throws<InvalidOperationException>(() => view.Navigate("https://example.invalid/"));
        Assert.Throws<InvalidOperationException>(() => view.NavigateToHtml("<script>bad</script>"));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        view.Run(timeout.Token);
        Assert.Equal(0, commandCalls);
        Assert.Contains("navigation", denied);
        Assert.Contains("new_window", denied);
    });

    [NativeFact]
    public void ApplicationMustBeLoadedBeforeAnyNavigation() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        Assert.True(view.SupportsLocalApplications);
        view.NavigateToHtml("ordinary unprivileged page");
        Assert.Throws<InvalidOperationException>(() => view.LoadApplication(
            LocalApplicationTests.Build((text, _) => Task.FromResult(text))));
    });

    [NativeFact]
    public void ReloadCancelsOldDocumentCommandsBeforeNewDocumentRuns() => NativeLifecycleTests.RunSta(() =>
    {
        using var view = new BrowserView();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool newDocument = false;
        view.MessageReceived += (_, message) =>
        {
            if (message == "new-document") { newDocument = true; view.Close(); }
        };
        view.LoadApplication(new LocalApplication.Builder()
            .AddText("/index.html", "text/html", """<script src="/first.js"></script>""")
            .AddText("/first.js", "text/javascript", """
                wdHost.request('slow','x').catch(() => {});
                """)
            .AddText("/second.html", "text/html", """<script src="/second.js"></script>""")
            .AddText("/second.js", "text/javascript", "window.external.sendMessage('new-document');")
            .AddCommand("slow", BridgeJsonContext.Default.String, BridgeJsonContext.Default.String,
                async (_, token) =>
                {
                    started.SetResult();
                    try { await Task.Delay(Timeout.Infinite, token); }
                    finally { canceled.TrySetResult(); }
                    return "never";
                }).Build());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!started.Task.IsCompleted)
        {
            timeout.Token.ThrowIfCancellationRequested();
            view.ProcessEvents();
            // Windows native messages are pumped by Run, not ProcessEvents.
            if (!started.Task.IsCompleted)
            {
                var poll = NativeMethods.Poll(0, 1);
                Assert.Equal(1, poll);
            }
        }
        view.Navigate(new Uri(view.ApplicationUri!, "/second.html").AbsoluteUri);
        view.Run(timeout.Token);
        Assert.True(newDocument);
        Assert.True(canceled.Task.Wait(TimeSpan.FromSeconds(5)));
    });
}
