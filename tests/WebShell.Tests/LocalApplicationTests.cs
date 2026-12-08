using System.Text.Json;
using Xunit;

namespace WPFDevelopers.WebBrowser.Tests;

public sealed class LocalApplicationTests
{
    [Theory]
    [InlineData("../index.html")]
    [InlineData("/a/../index.html")]
    [InlineData("/a//b")]
    [InlineData("/a%2fb")]
    [InlineData("/a\\b")]
    [InlineData("/a?x")]
    [InlineData("//host/a")]
    public void AssetPathsRejectTraversalAndAmbiguousNames(string path) =>
        Assert.Throws<ArgumentException>(() => new LocalApplication.Builder().AddText(path, "text/plain", "x"));

    [Fact]
    public void CatalogCopiesBytesAndBuildsSnapshots()
    {
        byte[] bytes = [1, 0, 255];
        var builder = new LocalApplication.Builder().AddBytes("/index.html", "text/html", bytes);
        var snapshot = builder.Build();
        bytes[0] = 9;
        builder.AddText("/later.txt", "text/plain", "later");
        Assert.Single(snapshot.Assets);
        Assert.Equal(new byte[] { 1, 0, 255 }, snapshot.Assets.Single().Bytes);
    }

    [Fact]
    public void InvalidMimeDuplicateAssetsAndMissingEntryAreRejected()
    {
        var builder = new LocalApplication.Builder();
        Assert.Throws<ArgumentException>(() => builder.AddText("/a", "text/html\r\nX: injected", ""));
        Assert.Throws<ArgumentException>(() => builder.AddText("/a", "invalid", ""));
        Assert.Throws<ArgumentException>(() => builder.Build());
        builder.AddText("/index.html", "text/html", "");
        Assert.Throws<ArgumentException>(() => builder.AddText("/index.html", "text/html", "duplicate"));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddBytes("/large", "text/plain", new byte[8 * 1024 * 1024 + 1]));
    }

    [Fact]
    public async Task CommandsUseExplicitMetadataAndReturnStructuredResults()
    {
        using var protocol = new ApplicationProtocol(Build(async (text, _) => { await Task.Yield(); return text + "!"; }));
        protocol.Synchronize(1);
        protocol.Receive(1, Request("1", "echo", JsonSerializer.SerializeToElement("hello")));
        var reply = await Reply(protocol, 1);
        Assert.Equal("hello!", reply.Value?.GetString());
        Assert.Null(reply.Error);
    }

    [Fact]
    public async Task UnknownCommandsInvalidArgumentsAndFailuresAreDistinct()
    {
        using var protocol = new ApplicationProtocol(Build((_, _) => throw new InvalidOperationException("private-detail")));
        protocol.Synchronize(1);
        protocol.Receive(1, Request("1", "missing", JsonSerializer.SerializeToElement("x")));
        Assert.Equal("command_not_registered", (await Reply(protocol, 1)).Error);
        protocol.Receive(1, Request("2", "echo", JsonSerializer.SerializeToElement(123)));
        var failures = new List<Exception>();
        Assert.Equal("invalid_argument", (await Reply(protocol, 1, failures)).Error);
        Assert.IsType<ApplicationArgumentException>(Assert.Single(failures));
        protocol.Receive(1, Request("3", "echo", JsonSerializer.SerializeToElement("x")));
        failures.Clear();
        Assert.Equal("command_failed", (await Reply(protocol, 1, failures)).Error);
        Assert.Equal("private-detail", Assert.Single(failures).Message);
    }

    [Fact]
    public async Task CancellationIsExplicitAndFreesSlot()
    {
        using var protocol = new ApplicationProtocol(Build(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return "never";
        }));
        protocol.Synchronize(1);
        protocol.Receive(1, Request("1", "echo", JsonSerializer.SerializeToElement("x")));
        protocol.Receive(1, Request("1", "echo", default, cancel: true));
        Assert.Equal("canceled_or_timed_out", (await Reply(protocol, 1)).Error);
    }

    [Fact]
    public async Task NavigationInvalidatesQueuedAndRunningRequests()
    {
        int calls = 0;
        var returned = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var protocol = new ApplicationProtocol(Build((_, _) =>
        {
            Interlocked.Increment(ref calls);
            return returned.Task;
        }));
        protocol.Synchronize(1);
        protocol.Receive(1, Request("1", "echo", JsonSerializer.SerializeToElement("old")));
        await WaitUntil(() => Volatile.Read(ref calls) == 1);
        protocol.Synchronize(2);
        returned.SetResult("old-result");
        protocol.Receive(1, Request("2", "echo", JsonSerializer.SerializeToElement("stale")));
        await Task.Delay(20);
        var replies = new List<string>();
        protocol.Drain(2, replies.Add, error => throw error);
        Assert.Empty(replies);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task CapacityAndReplayLimitsAreEnforced()
    {
        using var protocol = new ApplicationProtocol(Build(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return "never";
        }));
        protocol.Synchronize(1);
        for (int i = 1; i <= 33; i++)
            protocol.Receive(1, Request(i.ToString(), "echo", JsonSerializer.SerializeToElement("x")));
        Assert.Equal("busy", (await Reply(protocol, 1)).Error);
        Assert.Throws<InvalidOperationException>(() =>
            protocol.Receive(1, Request("1", "echo", JsonSerializer.SerializeToElement("duplicate"))));
        Assert.Throws<JsonException>(() => protocol.Receive(1, """{"Version":2}"""));
    }

    [Fact]
    public async Task ThirtySecondDeadlineCancelsTheHandlerAndReturnsAnError()
    {
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var protocol = new ApplicationProtocol(Build(async (_, token) =>
        {
            try { await Task.Delay(Timeout.Infinite, token); }
            finally { canceled.TrySetResult(); }
            return "never";
        }));
        protocol.Synchronize(1);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        protocol.Receive(1, Request("1", "echo", JsonSerializer.SerializeToElement("x")));
        string? text = null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        while (text is null)
        {
            await Task.Delay(10, timeout.Token);
            protocol.Drain(1, value => text = value, error => throw error);
        }
        Assert.InRange(clock.Elapsed.TotalSeconds, 29, 40);
        Assert.Equal("canceled_or_timed_out",
            JsonSerializer.Deserialize(text, BridgeJsonContext.Default.ApplicationReply)!.Error);
        await canceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task RequestResultAndDocumentLimitsHaveExplicitOutcomes()
    {
        using var protocol = new ApplicationProtocol(Build((_, _) => Task.FromResult(new string('x', 65536))));
        protocol.Synchronize(1);
        protocol.Receive(1, Request("1", "echo", JsonSerializer.SerializeToElement("x")));
        Assert.Equal("result_too_large", (await Reply(protocol, 1)).Error);
        Assert.Throws<InvalidOperationException>(() => protocol.Receive(1, new string('\u4e2d', 22000)));
        for (int i = 2; i <= 4096; i++)
        {
            protocol.Receive(1, Request(i.ToString(), "unknown", JsonSerializer.SerializeToElement("x")));
            protocol.Drain(1, _ => { }, error => throw error);
        }
        protocol.Receive(1, Request("4097", "unknown", JsonSerializer.SerializeToElement("x")));
        Assert.Equal("document_request_limit", (await Reply(protocol, 1)).Error);
    }

    internal static LocalApplication Build(Func<string, CancellationToken, Task<string>> handler) =>
        new LocalApplication.Builder()
            .AddText("/index.html", "text/html", "<h1>Local</h1>")
            .AddCommand("echo", BridgeJsonContext.Default.String, BridgeJsonContext.Default.String, handler)
            .Build();

    private const string DocumentId = "10c09d50-6515-4efa-9916-4d86c80723ec";
    private static string Request(string key, string command, JsonElement argument, bool cancel = false) =>
        JsonSerializer.Serialize(new ApplicationRequest(1, DocumentId, key, command,
            argument.ValueKind == JsonValueKind.Undefined ? JsonSerializer.SerializeToElement<string?>(null) : argument,
            cancel), BridgeJsonContext.Default.ApplicationRequest);

    private static async Task<ApplicationReply> Reply(ApplicationProtocol protocol, long epoch, List<Exception>? failures = null)
    {
        string? text = null;
        await WaitUntil(() =>
        {
            protocol.Drain(epoch, json => text = json, error => failures?.Add(error));
            return text is not null;
        });
        return JsonSerializer.Deserialize(text!, BridgeJsonContext.Default.ApplicationReply)!;
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
            await Task.Delay(5, timeout.Token);
    }
}
