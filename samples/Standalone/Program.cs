using Wivaryn;

internal static class Program
{
    private const string SmokeMessage = "NativeAOT: \"quoted\"\\path\n\u4e2d\u6587\0\U0001f600";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            using var browser = new BrowserView(new BrowserOptions
            {
                Title = "Independent NativeAOT WebView",
                EnableDeveloperTools = true,
                EnableDefaultContextMenu = false
            });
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
                  <p>No UI framework dependency.</p>
                  <button onclick="window.external.sendMessage('Hello from JavaScript')">Send to C#</button>
                  <pre id="result"></pre>
                  <h2>Audio and video playback</h2>
                  <p>These MDN CC0 test samples require an internet connection.</p>
                  <h3>Audio: T-Rex roar</h3>
                  <audio controls preload="none">
                    <source src="https://interactive-examples.mdn.mozilla.net/media/cc0-audio/t-rex-roar.mp3" type="audio/mpeg">
                    Your browser does not support HTML audio.
                  </audio>
                  <h3>Video: Flower</h3>
                  <video controls preload="metadata" width="640" style="max-width: 100%; height: auto">
                    <source src="https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4" type="video/mp4">
                    Your browser does not support HTML video.
                  </video>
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
