namespace WPFDevelopers.WebBrowser;

internal sealed class UiWorkQueue
{
    internal const int DispatchBudget = 128;

    private sealed class Work(Action action, TaskCompletionSource? completion)
    {
        internal readonly Action Action = action;
        internal readonly TaskCompletionSource? Completion = completion;
        internal LinkedListNode<Work>? Node;
    }

    private readonly object _gate = new();
    private readonly LinkedList<Work> _pending = new();
    private Exception? _stopped;

    internal void Post(Action action)
    {
        lock (_gate)
        {
            if (_stopped is { } error)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
            var work = new Work(action, null);
            work.Node = _pending.AddLast(work);
        }
    }

    internal Task Enqueue(Action action, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var work = new Work(action, completion);
        lock (_gate)
        {
            if (_stopped is { } error)
                return Task.FromException(error);
            work.Node = _pending.AddLast(work);
        }
        return AwaitCompletion(work, cancellationToken);
    }

    private async Task AwaitCompletion(Work work, CancellationToken cancellationToken)
    {
        using var registration = cancellationToken.Register(() =>
        {
            lock (_gate)
            {
                if (work.Node?.List is null)
                    return;
                _pending.Remove(work.Node);
            }
            work.Completion!.TrySetCanceled(cancellationToken);
        });
        await work.Completion!.Task.ConfigureAwait(false);
    }

    internal void Drain()
    {
        int budget;
        lock (_gate)
            budget = Math.Min(DispatchBudget, _pending.Count);
        for (int i = 0; i < budget; i++)
        {
            Work work;
            lock (_gate)
            {
                if (_pending.First is not { } node)
                    return;
                work = node.Value;
                _pending.RemoveFirst();
            }
            if (work.Completion is null)
                work.Action();
            else
            {
                try
                {
                    work.Action();
                    work.Completion.TrySetResult();
                }
                catch (Exception exception) { work.Completion.TrySetException(exception); }
            }
        }
    }

    internal void Stop(Exception error)
    {
        Work[] pending;
        lock (_gate)
        {
            if (_stopped is not null)
                return;
            _stopped = error;
            pending = _pending.ToArray();
            _pending.Clear();
        }
        foreach (var work in pending)
            work.Completion?.TrySetException(error);
    }
}
