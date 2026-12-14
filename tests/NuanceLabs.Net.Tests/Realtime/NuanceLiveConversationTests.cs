using System.Net;
using NuanceLabs.Net.Realtime;
using NuanceLabs.Net.Realtime.Transport;
using NuanceLabs.Net.Tests.Http;

namespace NuanceLabs.Net.Tests.Realtime;

public sealed class NuanceLiveConversationTests : IDisposable
{
    private const string ConversationId = "6f1c2a5e-0b7d-4c8e-9a3f-2d4b6e8f0a1c";

    private const string Created = $$"""{"id":"{{ConversationId}}","status":"created","created_at":"2026-12-10T12:00:00Z","updated_at":"2026-12-10T12:00:00Z"}""";

    private const string Admitted = """{"events":[{"type":"admitted","id":2,"livekit_url":"wss://room.example.test","token":"lk_token"}]}""";

    private const string Ended = """{"events":[{"type":"started","id":3,"seconds_remaining":3600},{"type":"ended","id":4,"reason":"close_requested"}]}""";

    private const string Abandoned = """{"status":"ended"}""";

    private static readonly NuanceLiveConversationOptions Fast = new()
    {
        Follow = new ConversationFollowOptions { RetryDelay = TimeSpan.FromMilliseconds(1), PollTimeout = TimeSpan.FromSeconds(5) },
        HangUpTimeout = TimeSpan.FromSeconds(2),
    };

    private readonly FakeHttpHandler _handler = new();
    private readonly HttpClient _httpClient;
    private readonly FakeConnector _connector = new();

    public NuanceLiveConversationTests() => _httpClient = new HttpClient(_handler);

    public void Dispose() => _httpClient.Dispose();

    private NuanceLiveConversation NewConversation() =>
        new(new NuanceConversationClient(_httpClient, "st_test_token"), _connector, Fast);

    private List<string> Paths() => _handler.Requests.Select(r => r.Method + " " + r.Uri.AbsolutePath).ToList();

    private static Func<CancellationToken, Task<HttpResponseMessage>> Hang(TaskCompletionSource reached) => async ct =>
    {
        reached.TrySetResult();
        await Task.Delay(Timeout.Infinite, ct);
        throw new InvalidOperationException("unreachable");
    };

    [Fact]
    public async Task JoinsWhenAdmittedAndReturnsTheEndedEvent()
    {
        _handler
            .Respond(HttpStatusCode.Created, Created)
            .Respond(HttpStatusCode.OK, Admitted)
            .Respond(HttpStatusCode.OK, Ended);
        var conversation = NewConversation();
        var seen = new List<string>();
        NuanceLiveSession? readySession = null;
        IRoomTransport? readyTransport = null;
        conversation.RouteEventReceived += (_, e) => seen.Add(e.Type);
        conversation.SessionReady = (session, transport, _) =>
        {
            readySession = session;
            readyTransport = transport;
            return Task.CompletedTask;
        };

        var ended = await conversation.RunAsync();

        Assert.Equal("close_requested", ended!.Reason);
        Assert.Equal(Guid.Parse(ConversationId), conversation.ConversationId);
        Assert.Equal(["admitted", "started", "ended"], seen);
        Assert.NotNull(readySession);
        Assert.Equal(new RoomJoinInfo("wss://room.example.test", "lk_token"), _connector.Joined.Single());
        var transport = _connector.Transports.Single();
        Assert.Same(transport, readyTransport);
        Assert.Equal(1, transport.DisconnectCalls);
        Assert.False(transport.HasSubscribers);
        Assert.Empty(transport.Sent);
        Assert.DoesNotContain(Paths(), p => p.EndsWith("/abandon", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CancellingBeforeTheRoomIsJoinedAbandonsTheConversation()
    {
        var polling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler
            .Respond(HttpStatusCode.Created, Created)
            .Respond(Hang(polling))
            .Respond(HttpStatusCode.OK, Abandoned);
        using var cts = new CancellationTokenSource();
        var run = NewConversation().RunAsync(cts.Token);
        await polling.Task.WaitAsync(TestTimeouts.Wait);

        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Equal($"POST /conversation/{ConversationId}/abandon", Paths()[^1]);
        Assert.Empty(_connector.Joined);
    }

    [Fact]
    public async Task AnErrorBeforeTheRoomIsJoinedAbandonsAndIsRethrown()
    {
        _handler
            .Respond(HttpStatusCode.Created, Created)
            .Respond(HttpStatusCode.Unauthorized, """{"detail":"Session token already used.","code":"token_used"}""")
            .Respond(HttpStatusCode.OK, Abandoned);

        var error = await Assert.ThrowsAsync<NuanceApiException>(() => NewConversation().RunAsync());

        Assert.Equal("token_used", error.Code);
        Assert.Equal($"POST /conversation/{ConversationId}/abandon", Paths()[^1]);
    }

    [Fact]
    public async Task CancellingAfterTheSessionStartedHangsUpAndLeaves()
    {
        var polling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler
            .Respond(HttpStatusCode.Created, Created)
            .Respond(HttpStatusCode.OK, Admitted)
            .Respond(Hang(polling));
        using var cts = new CancellationTokenSource();
        var conversation = NewConversation();
        NuanceLiveSession? readySession = null;
        conversation.SessionReady = (session, transport, _) =>
        {
            readySession = session;
            ((FakeRoomTransport)transport).ReceiveEvent("""{"type":"session.started","event_id":"evt_0","session":{}}""");
            return Task.CompletedTask;
        };
        var run = conversation.RunAsync(cts.Token);
        await polling.Task.WaitAsync(TestTimeouts.Wait);
        await readySession!.Started.WaitAsync(TestTimeouts.Wait);

        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        var transport = _connector.Transports.Single();
        Assert.Equal("session.close", transport.Sent.Single().Json["type"]!.GetValue<string>());
        Assert.Equal(1, transport.DisconnectCalls);
        Assert.DoesNotContain(Paths(), p => p.EndsWith("/abandon", StringComparison.Ordinal));
    }

    [Fact]
    public async Task HandlersSetInSessionReadySeeAnEventSentImmediatelyOnJoin()
    {
        var polling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler
            .Respond(HttpStatusCode.Created, Created)
            .Respond(HttpStatusCode.OK, Admitted)
            .Respond(Hang(polling));
        _connector.OnConnect = transport =>
            transport.ReceiveEvent("""{"type":"session.started","event_id":"evt_0","session":{}}""");
        using var cts = new CancellationTokenSource();
        var events = new Recorder<LiveEvent>();
        var conversation = NewConversation();
        conversation.SessionReady = async (session, _, ct) =>
        {
            await Task.Delay(100, ct);
            session.EventReceived += events.Add;
        };
        var run = conversation.RunAsync(cts.Token);

        var first = await events.WaitForAsync(_ => true);
        await polling.Task.WaitAsync(TestTimeouts.Wait);
        await cts.CancelAsync();

        Assert.IsType<SessionStartedEvent>(first);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task AFailingDisconnectDoesNotHideTheEndOrSkipDisposal()
    {
        _handler
            .Respond(HttpStatusCode.Created, Created)
            .Respond(HttpStatusCode.OK, Admitted)
            .Respond(HttpStatusCode.OK, Ended);
        _connector.OnConnect = transport => transport.DisconnectFailure = new NotSupportedException("unusual");

        var ended = await NewConversation().RunAsync();

        Assert.Equal("close_requested", ended!.Reason);
        var transport = _connector.Transports.Single();
        Assert.Equal(1, transport.DisconnectCalls);
        Assert.Equal(1, transport.DisposeCalls);
        Assert.False(transport.HasSubscribers);
    }

    [Fact]
    public async Task AFailingDisconnectDoesNotReplaceTheRunsException()
    {
        _handler
            .Respond(HttpStatusCode.Created, Created)
            .Respond(HttpStatusCode.OK, Admitted);
        _connector.OnConnect = transport => transport.DisconnectFailure = new NotSupportedException("unusual");
        var conversation = NewConversation();
        conversation.SessionReady = (_, _, _) => throw new FormatException("from the host");

        var thrown = await Assert.ThrowsAsync<FormatException>(() => conversation.RunAsync());

        Assert.Equal("from the host", thrown.Message);
        var transport = _connector.Transports.Single();
        Assert.Equal(1, transport.DisconnectCalls);
        Assert.Equal(1, transport.DisposeCalls);
    }

    [Fact]
    public async Task RunsOnlyOnce()
    {
        _handler
            .Respond(HttpStatusCode.Created, Created)
            .Respond(HttpStatusCode.OK, Admitted)
            .Respond(HttpStatusCode.OK, Ended);
        var conversation = NewConversation();
        await conversation.RunAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => conversation.RunAsync());
    }

    private sealed class FakeConnector : IRoomConnector
    {
        public List<RoomJoinInfo> Joined { get; } = [];

        public List<FakeRoomTransport> Transports { get; } = [];

        public Action<FakeRoomTransport>? OnConnect { get; set; }

        public Task<IRoomTransport> ConnectAsync(RoomJoinInfo join, CancellationToken cancellationToken = default)
        {
            Joined.Add(join);
            var transport = new FakeRoomTransport();
            Transports.Add(transport);
            OnConnect?.Invoke(transport);
            return Task.FromResult<IRoomTransport>(transport);
        }
    }
}
