using System.Text.Json.Nodes;
using NuanceLabs.Net.Realtime;

namespace NuanceLabs.Net.Tests.Realtime;

public sealed class LiveEventTests
{
    [Fact]
    public void SessionStartedReadsTheSession()
    {
        var parsed = Parse("""
            {"type":"session.started","event_id":"evt_1","session":{"expires_at":1765400000,"delegation":{"type":"responses"},"runtime_tools":[{"name":"stay_quiet"}]}}
            """);

        var started = Assert.IsType<SessionStartedEvent>(parsed);
        Assert.Equal("session.started", started.Type);
        Assert.Equal("evt_1", started.EventId);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1765400000), started.ExpiresAt);
        Assert.Equal("responses", started.Delegation?["type"]?.GetValue<string>());
        Assert.Equal("stay_quiet", started.RuntimeTools?[0]?["name"]?.GetValue<string>());
    }

    [Fact]
    public void SessionStartedWithoutSessionHasNoExpiry()
    {
        var started = Assert.IsType<SessionStartedEvent>(Parse("""{"type":"session.started"}"""));

        Assert.Null(started.ExpiresAt);
        Assert.Null(started.Delegation);
        Assert.Null(started.RuntimeTools);
    }

    [Fact]
    public void InputTranscriptDeltaReadsDelta()
    {
        var delta = Assert.IsType<InputTranscriptDeltaEvent>(Parse("""{"type":"session.input_transcript.delta","delta":" book a"}"""));

        Assert.Equal(" book a", delta.Delta);
    }

    [Fact]
    public void InputTranscriptDoneReadsTranscriptAndReplacement()
    {
        var done = Assert.IsType<InputTranscriptDoneEvent>(Parse("""
            {"type":"session.input_transcript.done","event_id":"evt_9","transcript":"book a table","replaces_event_id":"evt_7"}
            """));

        Assert.Equal("book a table", done.Transcript);
        Assert.Equal("evt_7", done.ReplacesEventId);
    }

    [Fact]
    public void InputTranscriptDoneFallsBackToText()
    {
        var done = Assert.IsType<InputTranscriptDoneEvent>(Parse("""{"type":"session.input_transcript.done","text":"hello"}"""));

        Assert.Equal("hello", done.Transcript);
        Assert.Null(done.ReplacesEventId);
    }

    [Fact]
    public void OutputTranscriptDeltaReadsTiming()
    {
        var delta = Assert.IsType<OutputTranscriptDeltaEvent>(Parse("""
            { "type": "session.output_transcript.delta", "delta": " It's light rain", "start_ms": 41230, "end_ms": 41890 }
            """));

        Assert.Equal(" It's light rain", delta.Delta);
        Assert.Equal(41230, delta.StartMs);
        Assert.Equal(41890, delta.EndMs);
    }

    [Fact]
    public void OutputAudioDoneReadsReason()
    {
        var done = Assert.IsType<OutputAudioDoneEvent>(Parse("""{"type":"session.output_audio.done","reason":"revised"}"""));

        Assert.Equal("revised", done.Reason);
    }

    [Fact]
    public void DelegationCreatedReadsIdAndTarget()
    {
        var created = Assert.IsType<DelegationCreatedEvent>(Parse("""
            { "type": "session.delegation.created", "delegation": { "id": "del_1", "type": "delegation", "target": "responses" } }
            """));

        Assert.Equal("del_1", created.DelegationId);
        Assert.Equal("responses", created.Target);
    }

    [Fact]
    public void ResponseEventReadsNestedEvent()
    {
        var response = Assert.IsType<ResponseEvent>(Parse("""
            { "type": "response.event", "delegation_id": "del_1", "event": { "type": "response.created", "response": { "id": "resp_1" } } }
            """));

        Assert.Equal("del_1", response.DelegationId);
        Assert.Equal("response.created", response.EventType);
        Assert.Equal("resp_1", response.Event["response"]?["id"]?.GetValue<string>());
    }

    [Fact]
    public void ErrorReadsEveryField()
    {
        var error = Assert.IsType<ErrorEvent>(Parse("""
            { "type": "error", "event_id": "evt_90", "error": { "type": "invalid_request_error", "code": "command_refused", "message": "the persona is not talking", "param": "seconds", "client_event_id": "stop_1" } }
            """));

        Assert.Equal("invalid_request_error", error.ErrorType);
        Assert.Equal("command_refused", error.Code);
        Assert.Equal("the persona is not talking", error.Message);
        Assert.Equal("seconds", error.Param);
        Assert.Equal("stop_1", error.ClientEventId);
    }

    [Fact]
    public void InfoReadsCodeAndMessage()
    {
        var info = Assert.IsType<InfoEvent>(Parse("""{"type":"info","code":"delegation_cancelled","message":"dropped"}"""));

        Assert.Equal("delegation_cancelled", info.Code);
        Assert.Equal("dropped", info.Message);
    }

    [Fact]
    public void SessionClosedReadsReasonAndMessage()
    {
        var closed = Assert.IsType<SessionClosedEvent>(Parse("""{"type":"session.closed","reason":"content","message":"This call ended."}"""));

        Assert.Equal("content", closed.Reason);
        Assert.Equal("This call ended.", closed.Message);
    }

    [Theory]
    [InlineData("session.quiet.started")]
    [InlineData("session.thinking.appended")]
    [InlineData("session.input_audio.muted")]
    [InlineData("session.updated")]
    [InlineData("session.usage.updated")]
    [InlineData("something.new")]
    public void OtherTypesArePlainEvents(string type)
    {
        var message = new JsonObject { ["type"] = type, ["extra"] = 1 };

        var parsed = LiveEvent.Parse(message);

        Assert.Equal(typeof(LiveEvent), parsed.GetType());
        Assert.Equal(type, parsed.Type);
        Assert.Same(message, parsed.Raw);
    }

    [Fact]
    public void MissingTypeIsEmpty()
    {
        Assert.Equal(string.Empty, Parse("""{"delta":"x"}""").Type);
    }

    private static LiveEvent Parse(string json) => LiveEvent.Parse((JsonObject)JsonNode.Parse(json)!);
}
