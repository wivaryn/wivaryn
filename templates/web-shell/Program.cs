using WebShell;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var assembly = typeof(Program).Assembly;
        using var htmlStream = assembly.GetManifestResourceStream("WebShellDemo.IndexHtml")
            ?? throw new InvalidOperationException("The embedded wwwroot/index.html is missing.");
        using var reader = new StreamReader(htmlStream);
        string html = reader.ReadToEnd();
        using var logoStream = assembly.GetManifestResourceStream("WebShellDemo.Logo")
            ?? throw new InvalidOperationException("The embedded wwwroot/logo.png is missing.");
        using var logoBytes = new MemoryStream();
        logoStream.CopyTo(logoBytes);
        html = html.Replace("src=\"logo.png\"",
            $"src=\"data:image/png;base64,{Convert.ToBase64String(logoBytes.ToArray())}\"",
            StringComparison.Ordinal);

        using var browser = new BrowserView(new BrowserOptions { Title = "web-shell" });
        using var timeout = new CancellationTokenSource();
        bool smoke = args.Contains("--smoke-test");
        bool passed = false;
        if (smoke)
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            browser.NavigationCompleted += (_, _) => browser.ExecuteJavaScript("""
                const logo = document.getElementById('logo');
                if (!logo || !document.querySelector('h1')?.textContent.includes('Hello web-shell')) {
                    window.external.sendMessage('web-shell-demo-failed');
                } else {
                    logo.decode().then(
                        () => window.external.sendMessage('web-shell-demo-ok'),
                        () => window.external.sendMessage('web-shell-demo-failed'));
                }
                """);
            browser.MessageReceived += (_, message) =>
            {
                passed = message == "web-shell-demo-ok";
                if (passed)
                    Console.WriteLine(message);
                else
                    Console.Error.WriteLine(message);
                browser.Close();
            };
        }
        browser.NavigateToHtml(html);
        browser.Run(timeout.Token);
        return smoke && !passed ? 1 : 0;
    }
}
