using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using System.Text.Json.Serialization;
using WPFDevelopers.WebBrowser;
using WPFDevelopers.WebBrowser.Avalonia;
using BrowserControl = WPFDevelopers.WebBrowser.Avalonia.WebBrowser;

[JsonSerializable(typeof(string))]
internal partial class DemoJson : JsonSerializerContext;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

public sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var status = new TextBlock { Text = "Loading...", Margin = new Thickness(12) };
            var browser = new BrowserControl();
            bool localApplication = desktop.Args?.Contains("--local-app-smoke-test") == true;
            bool smokeTest = localApplication || desktop.Args?.Contains("--smoke-test") == true;
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            timeout.Tick += (_, _) => { timeout.Stop(); desktop.Shutdown(1); };
            desktop.Exit += (_, _) => timeout.Stop();
            if (smokeTest) timeout.Start();
            browser.MessageReceived += (_, message) =>
            {
                status.Text = message;
                if (smokeTest && message == (localApplication ? "avalonia-local-ok" : "avalonia-ok"))
                {
                    timeout.Stop();
                    desktop.Shutdown();
                    return;
                }
                browser.SendMessage("Hello from Avalonia");
            };
            browser.NavigationCompleted += (_, url) =>
            {
                status.Text = url;
                if (smokeTest && !localApplication) browser.SendMessage("avalonia-smoke");
            };
            browser.Error += (_, error) =>
            {
                status.Text = $"WebView error: {error}";
                Console.Error.WriteLine(status.Text);
                if (smokeTest) desktop.Shutdown(1);
            };
            if (localApplication)
                browser.LoadApplication(new LocalApplication.Builder()
                    .AddText("/index.html", "text/html", """<script src="/main.js"></script>""")
                    .AddText("/main.js", "text/javascript", """
                        wdHost.request('echo','avalonia-local-ok')
                          .then(result => window.external.sendMessage(result))
                          .catch(error => window.external.sendMessage('FAIL: ' + error.message));
                        """)
                    .AddCommand("echo", DemoJson.Default.String, DemoJson.Default.String,
                        (text, _) => Task.FromResult(text))
                    .Build());
            else browser.NavigateToHtml("""
                <!doctype html><html><head><meta charset="utf-8"></head><body>
                <h1>Avalonia + independent WebView Core</h1>
                <button onclick="window.external.sendMessage('Hello from the embedded page')">Send</button>
                <pre id="result"></pre>
                <script>
                  window.addEventListener('message', e => {
                    document.getElementById('result').textContent = e.data;
                    if (e.data === 'avalonia-smoke') window.external.sendMessage('avalonia-ok');
                  });
                </script>
                </body></html>
                """);
            var panel = new DockPanel();
            DockPanel.SetDock(status, Dock.Top);
            panel.Children.Add(status);
            panel.Children.Add(browser);
            desktop.MainWindow = new Window
            {
                Title = "Avalonia WebView",
                Width = 1024,
                Height = 768,
                Content = panel
            };
            if (desktop.Args?.Contains("--tray") == true)
            {
                var tray = new AvaloniaTrayIcon(new TrayOptions { ToolTip = "Avalonia WebView tray" });
                var open = new TrayMenuItem("Show window");
                void ShowWindow(object? sender, EventArgs e)
                {
                    desktop.MainWindow.Show();
                    if (desktop.MainWindow.WindowState == WindowState.Minimized)
                        desktop.MainWindow.WindowState = WindowState.Normal;
                    desktop.MainWindow.Activate();
                }
                open.Click += ShowWindow;
                if (OperatingSystem.IsWindows())
                    tray.Icon.DoubleClick += ShowWindow;
                var quit = new TrayMenuItem("Quit");
                quit.Click += (_, _) => desktop.Shutdown();
                tray.Icon.SetMenu([open, TrayMenuItem.Separator(), quit]);
                tray.Icon.Error += (_, error) => status.Text = $"Tray error: {error}";
                desktop.Exit += (_, _) => tray.Dispose();
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
