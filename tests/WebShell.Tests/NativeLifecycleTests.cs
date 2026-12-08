using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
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

public sealed partial class NativeLifecycleTests
{
    [NativeFact]
    public void NativeCloseRejectsWorkBeforeManagedNotificationIsDispatched() => RunSta(() =>
    {
        using var view = new BrowserView();
        bool notified = false;
        view.Closed += (_, _) => notified = true;
        var work = view.InvokeAsync(() => throw new Exception("must not execute"));
        SendMessage(view.NativeHandle, 0x0010, 0, 0);
        Assert.False(notified);
        Assert.Throws<InvalidOperationException>(() => work.GetAwaiter().GetResult());
        Assert.Throws<InvalidOperationException>(() => view.PostMessage("late"));
        view.ProcessEvents();
        Assert.True(notified);
    });

    [NativeFact]
    public void ClosingHandlerCanCreateAnotherApplicationWindow() => RunSta(() =>
    {
        using var first = new BrowserView();
        BrowserView? next = null;
        Task? work = null;
        bool dispatched = false;
        first.Closed += (_, _) =>
        {
            next = new BrowserView();
            work = next.InvokeAsync(() => { dispatched = true; next.Close(); });
        };
        first.Close();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            BrowserApplication.Run(timeout.Token);
            Assert.NotNull(next);
            Assert.NotNull(work);
            work.GetAwaiter().GetResult();
            Assert.True(dispatched);
        }
        finally { next?.Dispose(); }
    });

    [NativeFact]
    public void WorkBudgetLetsOtherWindowsAndShutdownProgress() => RunSta(() =>
    {
        using var first = new BrowserView();
        using var second = new BrowserView();
        int count = 0;
        var pending = Enumerable.Range(0, UiWorkQueue.DispatchBudget * 4)
            .Select(_ => first.InvokeAsync(() => count++)).ToArray();
        var stop = second.InvokeAsync(() =>
        {
            Assert.Equal(UiWorkQueue.DispatchBudget, count);
            first.Close();
            second.Close();
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        BrowserApplication.Run(timeout.Token);
        stop.GetAwaiter().GetResult();
        foreach (var task in pending.Take(UiWorkQueue.DispatchBudget))
            task.GetAwaiter().GetResult();
        foreach (var task in pending.Skip(UiWorkQueue.DispatchBudget))
            Assert.Throws<InvalidOperationException>(() => task.GetAwaiter().GetResult());
    });

    [NativeFact]
    public void ApplicationLoopDispatchesAllWindowsAndSurvivesFirstClose() => RunSta(() =>
    {
        using var first = new BrowserView();
        using var second = new BrowserView();
        bool firstLoaded = false;
        bool secondLoaded = false;
        first.NavigationCompleted += (_, _) => { firstLoaded = true; first.Close(); };
        second.NavigationCompleted += (_, _) => { secondLoaded = true; second.Close(); };
        first.NavigateToHtml("<html>First</html>");
        second.NavigateToHtml("<html>Second</html>");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        BrowserApplication.Run(timeout.Token);
        Assert.True(firstLoaded);
        Assert.True(secondLoaded);
    });

    [NativeFact]
    public void InstanceLoopAlsoDispatchesOtherWindows() => RunSta(() =>
    {
        using var first = new BrowserView();
        using var second = new BrowserView();
        bool loaded = false;
        second.NavigationCompleted += (_, _) => { loaded = true; first.Close(); second.Close(); };
        second.NavigateToHtml("<html>Other window</html>");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        first.Run(timeout.Token);
        Assert.True(loaded);
    });

    [NativeFact]
    public void AsyncWorkUsesOwningThreadAndReportsFailures() => RunSta(() =>
    {
        using var view = new BrowserView();
        int ownerThread = Environment.CurrentManagedThreadId;
        var pending = Task.Run(() => view.InvokeAsync(() =>
            Assert.Equal(ownerThread, Environment.CurrentManagedThreadId)));
        var failure = view.InvokeAsync(() => throw new InvalidOperationException("async-work-failed"));
        using var cancellation = new CancellationTokenSource();
        var canceled = view.InvokeAsync(() => throw new Exception("must not execute"), cancellation.Token);
        cancellation.Cancel();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!pending.IsCompleted || !failure.IsCompleted || !canceled.IsCompleted)
        {
            timeout.Token.ThrowIfCancellationRequested();
            view.ProcessEvents();
            Thread.Sleep(1);
        }
        pending.GetAwaiter().GetResult();
        Assert.Equal("async-work-failed",
            Assert.Throws<InvalidOperationException>(() => failure.GetAwaiter().GetResult()).Message);
        Assert.True(canceled.IsCanceled);
    });

    [NativeFact]
    public void ClosingAndDisposingFailPendingAndFutureWork() => RunSta(() =>
    {
        using var closed = new BrowserView();
        var pending = closed.InvokeAsync(() => throw new Exception("must not execute"));
        closed.Close();
        Assert.Throws<InvalidOperationException>(() => pending.GetAwaiter().GetResult());
        Assert.Throws<InvalidOperationException>(() => closed.PostMessage("late"));
        var late = closed.InvokeAsync(() => { });
        Assert.Throws<InvalidOperationException>(() => late.GetAwaiter().GetResult());
        using var disposed = new BrowserView();
        var abandoned = disposed.InvokeAsync(() => { });
        disposed.Dispose();
        Assert.Throws<ObjectDisposedException>(() => abandoned.GetAwaiter().GetResult());
        Assert.Throws<ObjectDisposedException>(() => disposed.PostMessage("late"));
    });

    [NativeFact]
    public void ExplicitExitLeavesOwnershipWithCallerAndNestedLoopsAreRejected() => RunSta(() =>
    {
        using var view = new BrowserView();
        var exit = view.InvokeAsync(() =>
        {
            Assert.Throws<InvalidOperationException>(() => BrowserApplication.Run());
            BrowserApplication.Exit();
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        BrowserApplication.Run(timeout.Token);
        exit.GetAwaiter().GetResult();
        Assert.True(view.IsOpen);
        Assert.Throws<InvalidOperationException>(BrowserApplication.Exit);
        view.Close();
        BrowserApplication.Run(timeout.Token);
    });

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

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, uint message, nuint wparam, nint lparam);
}
