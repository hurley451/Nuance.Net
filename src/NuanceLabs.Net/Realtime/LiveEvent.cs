using System.Text.Json.Nodes;

namespace NuanceLabs.Net.Realtime;

/// <summary>
/// One whole event received on <see cref="NuanceLiveTopics.Events"/>. Types this SDK does not model further, such as
/// <c>session.quiet.started</c>, <c>session.updated</c> or <c>session.usage.updated</c>, are plain <see cref="LiveEvent"/>s.
/// </summary>
public class LiveEvent
{
    private protected LiveEvent(JsonObject raw)
    {
        Raw = raw;
        Type = LiveJson.GetString(raw, "type") ?? string.Empty;
        EventId = LiveJson.GetString(raw, "event_id");
    }

    /// <summary>The event's <c>type</c>, or an empty string when it had none.</summary>
    public string Type { get; }

    /// <summary>The event's <c>event_id</c>, when it has one.</summary>
    public string? EventId { get; }

    /// <summary>The event as it arrived, including fields this SDK does not read.</summary>
    public JsonObject Raw { get; }

    /// <summary>
    /// Reads <paramref name="message"/> as the typed event its <c>type</c> names, or as a plain <see cref="LiveEvent"/>.
    /// </summary>
    public static LiveEvent Parse(JsonObject message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return LiveJson.GetString(message, "type") switch
        {
            "session.started" => new SessionStartedEvent(message),
            "session.input_transcript.delta" => new InputTranscriptDeltaEvent(message),
            "session.input_transcript.done" => new InputTranscriptDoneEvent(message),
            "session.output_transcript.delta" => new OutputTranscriptDeltaEvent(message),
            "session.output_audio.done" => new OutputAudioDoneEvent(message),
            "session.delegation.created" => new DelegationCreatedEvent(message),
            "response.event" => new ResponseEvent(message),
            "error" => new ErrorEvent(message),
            "info" => new InfoEvent(message),
            "session.closed" => new SessionClosedEvent(message),
            _ => new LiveEvent(message),
        };
    }
}

/// <summary>
/// <c>session.started</c>: the persona hears the user, and the app may send events.
/// </summary>
public sealed class SessionStartedEvent : LiveEvent
{
    internal SessionStartedEvent(JsonObject raw)
        : base(raw)
    {
        var session = raw["session"] as JsonObject;
        var expiresAt = LiveJson.GetDouble(session, "expires_at");
        ExpiresAt = expiresAt is null ? null : DateTimeOffset.UnixEpoch.AddSeconds(expiresAt.Value);
        Delegation = session?["delegation"];
        RuntimeTools = session?["runtime_tools"];
    }

    /// <summary>When the conversation will end, from <c>session.expires_at</c>.</summary>
    public DateTimeOffset? ExpiresAt { get; }

    /// <summary>The tool settings as the conversation uses them, from <c>session.delegation</c>.</summary>
    public JsonNode? Delegation { get; }

    /// <summary>The persona's own tools as the conversation uses them, from <c>session.runtime_tools</c>.</summary>
    public JsonNode? RuntimeTools { get; }
}

/// <summary>
/// <c>session.input_transcript.delta</c>: a few of the user's words as they are heard.
/// </summary>
public sealed class InputTranscriptDeltaEvent : LiveEvent
{
    internal InputTranscriptDeltaEvent(JsonObject raw)
        : base(raw) => Delta = LiveJson.GetString(raw, "delta") ?? string.Empty;

    /// <summary>The words, with their own spaces.</summary>
    public string Delta { get; }
}

/// <summary>
/// <c>session.input_transcript.done</c>: the full text of what the user said in one turn.
/// </summary>
public sealed class InputTranscriptDoneEvent : LiveEvent
{
    internal InputTranscriptDoneEvent(JsonObject raw)
        : base(raw)
    {
        Transcript = LiveJson.GetString(raw, "transcript") ?? LiveJson.GetString(raw, "text");
        ReplacesEventId = LiveJson.GetString(raw, "replaces_event_id");
    }

    /// <summary>The turn's text, from <c>transcript</c>, or <c>text</c> when that is absent.</summary>
    public string? Transcript { get; }

    /// <summary>The <c>event_id</c> of an earlier version of the same turn that this one corrects.</summary>
    public string? ReplacesEventId { get; }
}

/// <summary>
/// <c>session.output_transcript.delta</c>: a few of the persona's words as it says them.
/// </summary>
public sealed class OutputTranscriptDeltaEvent : LiveEvent
{
    internal OutputTranscriptDeltaEvent(JsonObject raw)
        : base(raw)
    {
        Delta = LiveJson.GetString(raw, "delta") ?? string.Empty;
        StartMs = LiveJson.GetInt64(raw, "start_ms");
        EndMs = LiveJson.GetInt64(raw, "end_ms");
    }

    /// <summary>The words, with their own spaces.</summary>
    public string Delta { get; }

    /// <summary>When the words start, in milliseconds, from <c>start_ms</c>.</summary>
    public long? StartMs { get; }

    /// <summary>When the words end, in milliseconds, from <c>end_ms</c>.</summary>
    public long? EndMs { get; }
}

/// <summary>
/// <c>session.output_audio.done</c>: the persona finished speaking a reply.
/// </summary>
public sealed class OutputAudioDoneEvent : LiveEvent
{
    internal OutputAudioDoneEvent(JsonObject raw)
        : base(raw) => Reason = LiveJson.GetString(raw, "reason");

    /// <summary>Why the reply ended: <c>completed</c>, <c>interrupted</c> or <c>revised</c>.</summary>
    public string? Reason { get; }
}

/// <summary>
/// <c>session.delegation.created</c>: the persona started a request for the app's tools.
/// </summary>
public sealed class DelegationCreatedEvent : LiveEvent
{
    internal DelegationCreatedEvent(JsonObject raw)
        : base(raw)
    {
        var delegation = raw["delegation"] as JsonObject;
        DelegationId = LiveJson.GetString(delegation, "id");
        Target = LiveJson.GetString(delegation, "target");
    }

    /// <summary>The request's id, from <c>delegation.id</c>.</summary>
    public string? DelegationId { get; }

    /// <summary>Who handles the request, from <c>delegation.target</c>, such as <c>responses</c>.</summary>
    public string? Target { get; }
}

/// <summary>
/// <c>response.event</c>: one event of a tool request, wrapped with the request's id.
/// </summary>
public sealed class ResponseEvent : LiveEvent
{
    internal ResponseEvent(JsonObject raw)
        : base(raw)
    {
        DelegationId = LiveJson.GetString(raw, "delegation_id");
        Event = raw["event"] as JsonObject ?? new JsonObject();
        EventType = LiveJson.GetString(Event, "type");
    }

    /// <summary>The tool request's id, from <c>delegation_id</c>.</summary>
    public string? DelegationId { get; }

    /// <summary>The nested event, such as <c>response.created</c> or <c>response.output_item.done</c>.</summary>
    public JsonObject Event { get; }

    /// <summary>The nested event's <c>type</c>.</summary>
    public string? EventType { get; }
}

/// <summary>
/// <c>error</c>: something the app sent was refused, or the conversation hit a problem.
/// </summary>
public sealed class ErrorEvent : LiveEvent
{
    internal ErrorEvent(JsonObject raw)
        : base(raw)
    {
        var error = raw["error"] as JsonObject;
        ErrorType = LiveJson.GetString(error, "type");
        Code = LiveJson.GetString(error, "code");
        Message = LiveJson.GetString(error, "message");
        Param = LiveJson.GetString(error, "param");
        ClientEventId = LiveJson.GetString(error, "client_event_id");
    }

    /// <summary><c>error.type</c>: <c>invalid_request_error</c> or <c>server_error</c>.</summary>
    public string? ErrorType { get; }

    /// <summary><c>error.code</c>, the field to tell errors apart by.</summary>
    public string? Code { get; }

    /// <summary><c>error.message</c>, a description that can change.</summary>
    public string? Message { get; }

    /// <summary><c>error.param</c>, the field at fault.</summary>
    public string? Param { get; }

    /// <summary><c>error.client_event_id</c>, the <c>event_id</c> of the event the error answers.</summary>
    public string? ClientEventId { get; }
}

/// <summary>
/// <c>info</c>: a notice, not an error, such as <c>delegation_cancelled</c>.
/// </summary>
public sealed class InfoEvent : LiveEvent
{
    internal InfoEvent(JsonObject raw)
        : base(raw)
    {
        Code = LiveJson.GetString(raw, "code");
        Message = LiveJson.GetString(raw, "message");
    }

    /// <summary>The notice's <c>code</c>.</summary>
    public string? Code { get; }

    /// <summary>The notice's <c>message</c>.</summary>
    public string? Message { get; }
}

/// <summary>
/// <c>session.closed</c>: the conversation is over. Always the last event.
/// </summary>
public sealed class SessionClosedEvent : LiveEvent
{
    internal SessionClosedEvent(JsonObject raw)
        : base(raw)
    {
        Reason = LiveJson.GetString(raw, "reason");
        Message = LiveJson.GetString(raw, "message");
    }

    /// <summary>Why it ended, such as <c>close_requested</c>, <c>expired</c> or <c>error</c>.</summary>
    public string? Reason { get; }

    /// <summary>For a <c>content</c> or <c>age_check</c> end, the exact words to show the user.</summary>
    public string? Message { get; }
}
