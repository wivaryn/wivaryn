using System.Reflection;
using Wivaryn;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("The custom window demo requires Windows.");

            bool smoke = args.Contains("--smoke-test");
            bool ready = false;
            bool passed = false;
            using var timeout = new CancellationTokenSource();
            if (smoke) timeout.CancelAfter(TimeSpan.FromSeconds(25));
            using var view = new BrowserView(new BrowserOptions
            {
                Title = "Wivaryn Studio",
                Width = 1200,
                Height = 780,
                UseCustomTitleBar = true,
                CenterOnCursorScreen = true,
                EnableDeveloperTools = true,
                EnableDefaultContextMenu = false
            });
            view.SetWindowTheme(false, 0xF7F8FA);

            void SendState()
            {
                if (ready && view.IsOpen)
                    view.SendMessage(view.WindowState == BrowserWindowState.Maximized ? "maximized" : "normal");
            }

            view.WindowStateChanged += (_, _) => SendState();
            view.MessageReceived += (_, message) =>
            {
                switch (message)
                {
                    case "ready":
                        ready = true;
                        if (smoke)
                        {
                            view.Maximize();
                            if (view.WindowState != BrowserWindowState.Maximized)
                                throw new InvalidOperationException("Failed to maximize the window.");
                            view.Restore();
                            if (view.WindowState != BrowserWindowState.Normal)
                                throw new InvalidOperationException("Failed to restore the window.");
                        }
                        SendState();
                        if (smoke) view.SendMessage("smoke-test");
                        break;
                    case "smoke-ok":
                        if (!smoke) throw new InvalidOperationException("Unexpected smoke-test message.");
                        passed = true;
                        view.Close();
                        break;
                    case "minimize": view.Minimize(); break;
                    case "maximize":
                        if (view.WindowState == BrowserWindowState.Maximized) view.Restore();
                        else view.Maximize();
                        break;
                    case "close": view.Close(); break;
                    case "drag": view.BeginDrag(); break;
                    case "system-menu": view.ShowSystemMenu(); break;
                    case "resize-left": view.BeginResize(BrowserResizeEdge.Left); break;
                    case "resize-right": view.BeginResize(BrowserResizeEdge.Right); break;
                    case "resize-top": view.BeginResize(BrowserResizeEdge.Top); break;
                    case "resize-top-left": view.BeginResize(BrowserResizeEdge.TopLeft); break;
                    case "resize-top-right": view.BeginResize(BrowserResizeEdge.TopRight); break;
                    case "resize-bottom": view.BeginResize(BrowserResizeEdge.Bottom); break;
                    case "resize-bottom-left": view.BeginResize(BrowserResizeEdge.BottomLeft); break;
                    case "resize-bottom-right": view.BeginResize(BrowserResizeEdge.BottomRight); break;
                    default: throw new InvalidOperationException($"Unknown page message: {message}");
                }
            };
            using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CustomWindow.index.html")
                ?? throw new InvalidOperationException("The demo page is missing.");
            using var reader = new StreamReader(stream);
            view.NavigateToHtml(reader.ReadToEnd());
            BrowserApplication.Run(timeout.Token);
            if (smoke && passed) Console.WriteLine("custom-window-ok");
            return smoke && !passed ? 1 : 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
