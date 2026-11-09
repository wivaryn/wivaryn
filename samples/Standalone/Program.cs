using WPFDevelopers.WebBrowser;

internal static class Program
{
    private const string SmokeMessage = "NativeAOT: \"quoted\"\\path\n\u4e2d\u6587\0\U0001f600";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            using var browser = new BrowserView(new BrowserOptions { Title = "Independent NativeAOT WebView" });
            bool smokeTest = args.Contains("--smoke-test");
            using var timeout = new CancellationTokenSource();
            if (smokeTest) timeout.CancelAfter(TimeSpan.FromSeconds(20));
            bool received = false;
            Task? messageSubmission = null;
            browser.MessageReceived += (_, message) =>
            {
                if (smokeTest && message == SmokeMessage)
                {
                    Console.WriteLine("native-aot-ok");
                    received = true;
                    browser.Close();
                }
                else
                {
                    Console.WriteLine($"JavaScript: {message}");
                    browser.SendMessage($"C#: {message}");
                }
            };
            browser.NavigationCompleted += (_, url) =>
            {
                Console.WriteLine($"Loaded: {url}");
                if (smokeTest)
                    messageSubmission = Task.Run(() => browser.SendMessageAsync(SmokeMessage));
            };
            browser.Error += (_, error) => throw new InvalidOperationException(error);
            browser.NavigateToHtml("""
                <!doctype html>
                <html><head><meta charset="utf-8"><title>Standalone WebView</title></head>
                <body>
                  <h1>Independent, NativeAOT-compatible WebView</h1>
                  <p>No Avalonia, WPF or WinForms dependency.</p>
                  <button onclick="window.external.sendMessage('Hello from JavaScript')">Send to C#</button>
                  <pre id="result"></pre>
                  <script>
                    window.addEventListener('message', event => {
                      document.getElementById('result').textContent = event.data;
                      if (event.data === 'NativeAOT: "quoted"\\path\n\u4e2d\u6587\u0000\u{1f600}')
                        window.external.sendMessage(event.data);
                    });
                  </script>
                </body></html>
                """);
            BrowserApplication.Run(timeout.Token);
            messageSubmission?.GetAwaiter().GetResult();
            return smokeTest && !received ? 1 : 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
