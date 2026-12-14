using NuanceLabs.Net.Realtime;

namespace NuanceLabs.Net.Tests.Realtime;

internal sealed class SessionTestKit : IAsyncDisposable
{
    private SessionTestKit(NuanceLiveSessionOptions? options)
    {
        Session = new NuanceLiveSession(Transport, options);
        Session.EventReceived += Events.Add;
        Session.ToolCallReceived += Calls.Add;
        Session.ToolRequestFailed += Failures.Add;
        Session.BackgroundError += Errors.Add;
    }

    public FakeRoomTransport Transport { get; } = new();

    public NuanceLiveSession Session { get; }

    public Recorder<LiveEvent> Events { get; } = new();

    public Recorder<ToolCall> Calls { get; } = new();

    public Recorder<ResponseEvent> Failures { get; } = new();

    public Recorder<Exception> Errors { get; } = new();

    public static SessionTestKit Create(NuanceLiveSessionOptions? options = null) => new(options);

    public static async Task<SessionTestKit> CreateStartedAsync(NuanceLiveSessionOptions? options = null)
    {
        var kit = new SessionTestKit(options);
        kit.Transport.ReceiveEvent("""{"type":"session.started","event_id":"evt_0","session":{}}""");
        await kit.Session.Started.WaitAsync(TestTimeouts.Wait);
        return kit;
    }

    public Task<LiveEvent> ReceiveAndWaitAsync(string json, string eventId)
    {
        Transport.ReceiveEvent(json);
        return Events.WaitForAsync(e => e.EventId == eventId);
    }

    public ValueTask DisposeAsync() => Session.DisposeAsync();
}
