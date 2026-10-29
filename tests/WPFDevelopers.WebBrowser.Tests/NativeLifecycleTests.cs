using System.Runtime.ExceptionServices;
using Xunit;

namespace WPFDevelopers.WebBrowser.Tests;

public sealed class NativeFactAttribute : FactAttribute
{
    public NativeFactAttribute()
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("WB_NATIVE_TESTS") != "1")
            Skip = "Requires Windows, a desktop session, the native bridge and WB_NATIVE_TESTS=1.";
    }
}

public sealed class NativeLifecycleTests
{
    [NativeFact]
    public void DisposeDuringInitializationDoesNotInvalidateLaterCallbacks() => RunSta(() =>
    {
        var pending = new BrowserView();
        pending.NavigateToHtml("<html>Abandoned initialization</html>");
        pending.Dispose();
        pending.Dispose();
        Assert.Throws<ObjectDisposedException>(() => _ = pending.NativeHandle);
        using var active = new BrowserView();
        bool loaded = false;
        active.NavigationCompleted += (_, _) => { loaded = true; active.Close(); };
        active.NavigateToHtml("<html>Active</html>");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        active.Run(timeout.Token);
        Assert.True(loaded);
    });

    [NativeFact]
    public void DisposeFromNavigationHandlerIsSafe() => RunSta(() =>
    {
        using var view = new BrowserView();
        bool loaded = false;
        view.NavigationCompleted += (_, _) => { loaded = true; view.Dispose(); };
        view.NavigateToHtml("<html>Dispose on navigation</html>");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        view.Run(timeout.Token);
        Assert.True(loaded);
    });

    [NativeFact]
    public void OperationsOnOtherThreadsAreRejected() => RunSta(() =>
    {
        using var view = new BrowserView();
        Task.Run(() =>
        {
            Assert.Throws<InvalidOperationException>(() => view.NavigateToHtml("wrong thread"));
            Assert.Throws<InvalidOperationException>(() => view.Close());
            Assert.Throws<InvalidOperationException>(() => view.ProcessEvents());
            Assert.Throws<InvalidOperationException>(() => view.Dispose());
        }).GetAwaiter().GetResult();
        view.Close();
        Assert.False(view.IsOpen);
    });

    [NativeFact]
    public void ManagedHandlerExceptionsPropagateOutsideNativeCallbacks() => RunSta(() =>
    {
        using var view = new BrowserView();
        view.NavigationCompleted += (_, _) => throw new InvalidOperationException("handler-fault");
        view.NavigateToHtml("<html>Event exception</html>");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var exception = Assert.Throws<InvalidOperationException>(() => view.Run(timeout.Token));
        Assert.Equal("handler-fault", exception.Message);
    });

    [NativeFact]
    public void NullTerminatedNativeInputsAreNotSilentlyTruncated() => RunSta(() =>
    {
        using var view = new BrowserView();
        Assert.Throws<ArgumentException>(() => view.Navigate("https://example.com/\0suffix"));
        Assert.Throws<ArgumentException>(() => view.NavigateToHtml("<html>\0suffix"));
        Assert.Throws<ArgumentException>(() => view.ExecuteJavaScript("true;\0false;"));
    });

    [NativeFact]
    public void CancellationDoesNotRequireAnotherNativeEvent() => RunSta(() =>
    {
        using var view = new BrowserView();
        using var timeout = new CancellationTokenSource();
        timeout.Cancel();
        Assert.Throws<OperationCanceledException>(() => view.Run(timeout.Token));
    });

    internal static void RunSta(Action action)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("These native lifecycle tests require Windows.");
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception exception) { failure = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
