using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WPFDevelopers.WebBrowser;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ApplicationRequest(int Version, string Document, string Key, string Command,
    JsonElement Argument, bool Cancel);
internal sealed record ApplicationReply(int Version, string Document, string Key,
    JsonElement? Value, string? Error);

internal sealed class ApplicationProtocol(LocalApplication application) : IDisposable
{
    private sealed class Pending : IDisposable
    {
        private readonly object _gate = new();
        private readonly CancellationTokenSource _source = new();
        private bool _disposed;
        internal CancellationToken Token { get; }

        internal Pending() => Token = _source.Token;

        internal void Cancel()
        {
            lock (_gate)
                if (!_disposed)
                    _source.Cancel();
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                _source.Dispose();
            }
        }
    }
    private sealed record Completed(long Epoch, ApplicationReply Reply);
    private readonly Dictionary<(string Document, string Key), Pending> _pending = [];
    private readonly HashSet<(string Document, string Key)> _seen = [];
    private readonly ConcurrentQueue<Completed> _completed = new();
    private long _epoch;
    private volatile bool _disposed;

    internal void Synchronize(long epoch)
    {
        if (_epoch == epoch)
            return;
        _seen.Clear();
        _epoch = epoch;
        CancelPending();
    }

    internal void Receive(long epoch, string text)
    {
        if (_disposed || epoch != _epoch)
            return;
        if (System.Text.Encoding.UTF8.GetByteCount(text) > 65536)
            throw new InvalidOperationException("Application requests are limited to 64 KiB.");
        var request = JsonSerializer.Deserialize(text, BridgeJsonContext.Default.ApplicationRequest)
            ?? throw new JsonException("An application request is required.");
        if (request.Version != 1 || !Guid.TryParseExact(request.Document, "D", out _)
            || !long.TryParse(request.Key, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out long key) || key <= 0
            || string.IsNullOrEmpty(request.Command))
            throw new JsonException("Invalid application protocol envelope.");
        var identity = (request.Document, request.Key);
        if (request.Cancel)
        {
            if (_pending.TryGetValue(identity, out var pending))
                pending.Cancel();
            return;
        }
        LocalApplication.ValidateName(request.Command);
        if (_seen.Contains(identity))
            throw new InvalidOperationException("Duplicate application request key.");
        if (_seen.Count >= 4096)
        {
            Reject("document_request_limit");
            return;
        }
        _seen.Add(identity);
        if (_pending.Count >= 32)
        {
            Reject("busy");
            return;
        }
        if (!application.TryGetCommand(request.Command, out var command) || command is null)
        {
            Reject("command_not_registered");
            return;
        }
        var operation = new Pending();
        _pending.Add(identity, operation);
        _ = Execute(command, request, epoch, operation);

        void Reject(string error) =>
            _completed.Enqueue(new(epoch, new(1, request.Document, request.Key, null, error)));
    }

    private async Task Execute(LocalApplication.Command command, ApplicationRequest request,
        long epoch, Pending operation)
    {
        var cancellationToken = operation.Token;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        ApplicationReply reply;
        try
        {
            // Handlers never run inside the native callback or on the browser UI thread.
            var value = await Task.Run(() => command(request.Argument, cancellationToken), cancellationToken)
                .WaitAsync(waitCancellation.Token).ConfigureAwait(false);
            reply = new(1, request.Document, request.Key, value, null);
            if (JsonSerializer.Serialize(reply, BridgeJsonContext.Default.ApplicationReply).Length > 65536)
                reply = new(1, request.Document, request.Key, null, "result_too_large");
        }
        catch (OperationCanceledException) when (waitCancellation.IsCancellationRequested)
        {
            try { operation.Cancel(); }
            catch (AggregateException exception) { _failures.Enqueue(exception); }
            reply = new(1, request.Document, request.Key, null, "canceled_or_timed_out");
        }
        catch (Exception exception)
        {
            reply = new(1, request.Document, request.Key, null,
                exception is ApplicationArgumentException ? "invalid_argument" : "command_failed");
            _failures.Enqueue(exception);
        }
        finally { operation.Dispose(); }
        if (!_disposed)
            _completed.Enqueue(new(epoch, reply));
    }

    private readonly ConcurrentQueue<Exception> _failures = new();

    internal void Drain(long epoch, Action<string> reply, Action<Exception> failure)
    {
        Synchronize(epoch);
        for (int i = 0; i < UiWorkQueue.DispatchBudget && _completed.TryDequeue(out var completed); i++)
        {
            if (_disposed || completed.Epoch != _epoch)
                continue;
            var result = completed.Reply;
            if (_pending.Remove((result.Document, result.Key), out var pending))
                pending.Dispose();
            reply(JsonSerializer.Serialize(result, BridgeJsonContext.Default.ApplicationReply));
        }
        for (int i = 0; i < UiWorkQueue.DispatchBudget && _failures.TryDequeue(out var error); i++)
            failure(error);
    }

    private void CancelPending()
    {
        List<Exception>? errors = null;
        var snapshot = _pending.Values.ToArray();
        _pending.Clear();
        foreach (var pending in snapshot)
        {
            try { pending.Cancel(); }
            catch (AggregateException exception) { (errors ??= []).Add(exception); }
            finally { pending.Dispose(); }
        }
        if (errors is not null)
            throw new AggregateException("Application cancellation callbacks failed.", errors);
    }

    public void Dispose()
    {
        _disposed = true;
        CancelPending();
    }
}
