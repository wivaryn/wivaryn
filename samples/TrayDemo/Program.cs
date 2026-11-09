using WPFDevelopers.WebBrowser;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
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
            tray.Run(timeout.Token);
            return smokeTest && !quitSelected ? 1 : 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
