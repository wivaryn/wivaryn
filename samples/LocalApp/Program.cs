using System.Text.Json.Serialization;
using WPFDevelopers.WebBrowser;

internal sealed record Greeting(string Name);
internal sealed record GreetingResult(string Text);

[JsonSerializable(typeof(Greeting))]
[JsonSerializable(typeof(GreetingResult))]
internal partial class AppJson : JsonSerializerContext;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            bool smoke = args.Contains("--smoke-test");
            using var view = new BrowserView(new BrowserOptions { Title = "Local application" });
            bool passed = false;
            view.MessageReceived += (_, message) =>
            {
                Console.WriteLine(message);
                if (smoke)
                {
                    if (message != "local-application-aot-ok")
                        throw new InvalidOperationException(message);
                    passed = true;
                    view.Close();
                }
            };
            view.PolicyDenied += (_, policy) => Console.Error.WriteLine($"Policy: {policy}");
            view.LoadApplication(new LocalApplication.Builder()
                .AddText("/index.html", "text/html; charset=utf-8", """
                    <!doctype html><meta charset="utf-8">
                    <title>Local application</title>
                    <h1>Memory-backed resources and explicit commands</h1>
                    <pre id="result">Loading...</pre><script type="module" src="/main.js"></script>
                    """)
                .AddText("/main.js", "text/javascript", """
                    try {
                      const result = await wdHost.request('greet', {Name:'NativeAOT'});
                      if (result.Text !== 'Hello, NativeAOT') throw new Error('Unexpected command result');
                      document.getElementById('result').textContent = result.Text;
                      window.external.sendMessage('local-application-aot-ok');
                    } catch(error) { window.external.sendMessage('FAIL: ' + error.message); }
                    """)
                .AddCommand("greet", AppJson.Default.Greeting, AppJson.Default.GreetingResult,
                    (argument, cancellationToken) =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        return Task.FromResult(new GreetingResult($"Hello, {argument.Name}"));
                    })
                .Build());
            using var timeout = new CancellationTokenSource();
            if (smoke) timeout.CancelAfter(TimeSpan.FromSeconds(25));
            BrowserApplication.Run(timeout.Token);
            return smoke && !passed ? 1 : 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
