using Xunit;

namespace WPFDevelopers.WebBrowser.Tests;

public sealed class UiWorkQueueTests
{
    [Fact]
    public async Task WorkRunsInOrderOnlyWhenDrained()
    {
        var queue = new UiWorkQueue();
        var values = new List<int>();
        var first = queue.Enqueue(() => values.Add(1), default);
        queue.Post(() => values.Add(2));
        var last = queue.Enqueue(() => values.Add(3), default);
        Assert.False(first.IsCompleted);
        Assert.Empty(values);
        queue.Drain();
        await Task.WhenAll(first, last);
        Assert.Equal([1, 2, 3], values);
    }

    [Fact]
    public async Task AwaitedFailureDoesNotAbortOtherWork()
    {
        var queue = new UiWorkQueue();
        var failed = queue.Enqueue(() => throw new InvalidOperationException("work-failed"), default);
        bool executed = false;
        var next = queue.Enqueue(() => executed = true, default);
        queue.Drain();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => failed);
        Assert.Equal("work-failed", error.Message);
        await next;
        Assert.True(executed);
    }

    [Fact]
    public void PostedFailurePropagatesToHost()
    {
        var queue = new UiWorkQueue();
        queue.Post(() => throw new InvalidOperationException("post-failed"));
        Assert.Equal("post-failed", Assert.Throws<InvalidOperationException>(queue.Drain).Message);
    }

    [Fact]
    public async Task PendingCancellationCompletesWithoutPumpingAndRemovesWork()
    {
        var queue = new UiWorkQueue();
        using var cancellation = new CancellationTokenSource();
        bool executed = false;
        var pending = queue.Enqueue(() => executed = true, cancellation.Token);
        cancellation.Cancel();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(cancellation.Token, error.CancellationToken);
        queue.Drain();
        Assert.False(executed);
    }

    [Fact]
    public async Task CancellationDoesNotInterruptRunningWork()
    {
        var queue = new UiWorkQueue();
        using var cancellation = new CancellationTokenSource();
        var work = queue.Enqueue(cancellation.Cancel, cancellation.Token);
        queue.Drain();
        await work;
        Assert.True(work.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task AlreadyCanceledWorkIsNeverQueued()
    {
        var queue = new UiWorkQueue();
        var work = queue.Enqueue(() => throw new InvalidOperationException(), new CancellationToken(true));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
        queue.Drain();
    }

    [Fact]
    public async Task StopFailsPendingAndFutureWork()
    {
        var queue = new UiWorkQueue();
        bool executed = false;
        var work = queue.Enqueue(() => executed = true, default);
        queue.Stop(new ObjectDisposedException("owner"));
        queue.Stop(new InvalidOperationException("must not replace original reason"));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => work);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => queue.Enqueue(() => { }, default));
        Assert.Throws<ObjectDisposedException>(() => queue.Post(() => { }));
        queue.Drain();
        Assert.False(executed);
    }

    [Fact]
    public async Task StoppingFromWorkRejectsRemainingTasks()
    {
        var queue = new UiWorkQueue();
        var first = queue.Enqueue(() => queue.Stop(new InvalidOperationException("closed")), default);
        var second = queue.Enqueue(() => throw new Exception("must not execute"), default);
        queue.Drain();
        await first;
        Assert.Equal("closed", (await Assert.ThrowsAsync<InvalidOperationException>(() => second)).Message);
    }

    [Fact]
    public void EachPassHasABudgetAndDefersRepostedWork()
    {
        var queue = new UiWorkQueue();
        int count = 0;
        for (int i = 0; i < UiWorkQueue.DispatchBudget + 1; i++)
            queue.Post(() => count++);
        queue.Drain();
        Assert.Equal(UiWorkQueue.DispatchBudget, count);
        queue.Drain();
        Assert.Equal(UiWorkQueue.DispatchBudget + 1, count);
        queue.Post(() => queue.Post(() => count++));
        queue.Drain();
        Assert.Equal(UiWorkQueue.DispatchBudget + 1, count);
        queue.Drain();
        Assert.Equal(UiWorkQueue.DispatchBudget + 2, count);
    }

    [Fact]
    public async Task ConcurrentCancellationAndShutdownCompleteEveryTask()
    {
        var queue = new UiWorkQueue();
        using var cancellation = new CancellationTokenSource();
        var work = Enumerable.Range(0, 1000)
            .Select(_ => queue.Enqueue(() => { }, cancellation.Token)).ToArray();
        await Task.WhenAll(Task.Run(cancellation.Cancel),
            Task.Run(() => queue.Stop(new ObjectDisposedException("owner"))));
        foreach (var task in work)
        {
            try { await task; }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException) { }
            Assert.True(task.IsCanceled || task.IsFaulted);
        }
    }
}
