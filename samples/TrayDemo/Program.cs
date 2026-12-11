using Wivaryn;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            using var browser = new BrowserView(new BrowserOptions
            {
                Title = "NativeAOT tray demo",
                EnableDeveloperTools = true,
                EnableDefaultContextMenu = false
            });
            browser.Error += (_, error) => throw new InvalidOperationException(error);
            browser.NavigateToHtml("""
                <!doctype html>
                <html><head><meta charset="utf-8"><title>Tray demo</title></head>
                <body>
                  <h1>NativeAOT tray demo</h1>
                  <p>Use the system tray icon to open the menu and interact with the application.</p>
                  <p>Closing this window leaves the tray running. Select Quit in the tray menu to exit.</p>
                </body></html>
                """);
            using var tray = new TrayIcon(new TrayOptions { ToolTip = "Independent NativeAOT tray" });
            if (OperatingSystem.IsWindows())
                tray.DoubleClick += (_, _) => Console.WriteLine("Tray icon double-clicked.");
            bool enabled = true;
            bool smokeTest = args.Contains("--smoke-test");
            bool quitSelected = false;
            void BuildMenu()
            {
                var hello = new TrayMenuItem("Say hello");
                hello.Click += (_, _) => Console.WriteLine("Hello from a native tray menu.");
                var toggle = new TrayMenuItem("Enable notifications")
                {
                    IsCheckable = true,
                    IsChecked = enabled
                };
                toggle.Click += (_, _) =>
                {
                    enabled = !enabled;
                    Console.WriteLine($"Notifications enabled: {enabled}");
                    BuildMenu();
                };
                var quit = new TrayMenuItem("Quit");
                quit.Click += (_, _) =>
                {
                    quitSelected = true;
                    Console.WriteLine("tray-menu-ok");
                    tray.Dispose();
                    if (browser.IsOpen)
                        browser.Close();
                };
                tray.SetMenu([
                    hello,
                    new TrayMenuItem("Options")
                    {
                        Items = [toggle, new TrayMenuItem("Unavailable") { IsEnabled = false }]
                    },
                    TrayMenuItem.Separator(),
                    quit
                ]);
            }
            BuildMenu();
            tray.SetToolTip("NativeAOT tray: open the menu to quit");
            tray.SetIcon(null);
            Console.WriteLine($"Tray ready. PID: {Environment.ProcessId}");
            using var timeout = new CancellationTokenSource();
            if (smokeTest) timeout.CancelAfter(TimeSpan.FromSeconds(30));
            BrowserApplication.Run(timeout.Token);
            return smokeTest && !quitSelected ? 1 : 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
