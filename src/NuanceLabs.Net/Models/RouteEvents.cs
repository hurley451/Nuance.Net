using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using NuanceLabs.Net.Realtime.Transport;

namespace NuanceLabs.Net;

/// <summary>
/// A conversation's events after the request's <c>after</c>.
/// </summary>
public sealed record SessionEvents
{
    /// <summary>Oldest first, each with an increasing id; empty when nothing happened while the request was held.</summary>
    public IReadOnlyList<ConversationRouteEvent> Events { get; init; } = [];
}

/// <summary>
/// One event from <c>GET /conversation/{id}/events</c>.
/// </summary>
[JsonConverter(typeof(ConversationRouteEventConverter))]
public abstract record ConversationRouteEvent
{
    /// <summary>The event's <c>type</c>.</summary>
    public abstract string Type { get; }

    /// <summary>The event's id; pass the largest one seen as <c>after</c>.</summary>
    public long Id { get; init; }
}

/// <summary>
/// <c>queued</c>: waiting for a slot.
/// </summary>
public sealed record QueuedEvent : ConversationRouteEvent
{
    /// <inheritdoc />
    public override string Type => "queued";

    /// <summary>Its place in the queue, where 0 is next.</summary>
    public int? Position { get; init; }

    /// <summary>Roughly how long until it is admitted, when known.</summary>
    public int? EstimatedWaitSeconds { get; init; }
}

/// <summary>
/// <c>preparing</c>: a runtime is held for the conversation and is getting ready.
/// </summary>
public sealed record PreparingEvent : ConversationRouteEvent
{
    /// <inheritdoc />
    public override string Type => "preparing";
}

/// <summary>
/// <c>admitted</c>: the conversation's room is ready to join.
/// </summary>
public sealed record AdmittedEvent : ConversationRouteEvent
{
    /// <inheritdoc />
    public override string Type => "admitted";

    /// <summary>The LiveKit server to join.</summary>
    public string LivekitUrl { get; init; } = string.Empty;

    /// <summary>The participant token to join it with.</summary>
    public string Token { get; init; } = string.Empty;

    /// <summary>The room to join, ready for a room connector.</summary>
    public RoomJoinInfo ToJoinInfo() => new(LivekitUrl, Token);

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"AdmittedEvent {{ Id = {Id}, LivekitUrl = {LivekitUrl} }}");
}

/// <summary>
/// <c>started</c>: the persona has started the conversation. Sent again if its time limit changes.
/// </summary>
public sealed record StartedEvent : ConversationRouteEvent
{
    /// <inheritdoc />
    public override string Type => "started";

    /// <summary>How long the conversation may run from when this answer arrived; <see langword="null"/> without a limit.</summary>
    public int? SecondsRemaining { get; init; }
}

/// <summary>
/// <c>ended</c>: the conversation is over. Nothing follows.
/// </summary>
public sealed record EndedEvent : ConversationRouteEvent
{
    /// <inheritdoc />
    public override string Type => "ended";

    /// <summary>Why it ended, such as <c>time_limit</c>, <c>close_requested</c> or <c>connection_lost</c>.</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>
/// An event type this SDK does not know yet.
/// </summary>
public sealed record UnknownRouteEvent : ConversationRouteEvent
{
    /// <summary>Creates an event of an unknown type.</summary>
    /// <param name="type">The event's <c>type</c>.</param>
    /// <param name="raw">The event as it arrived.</param>
    public UnknownRouteEvent(string type, JsonObject raw)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(raw);
        Type = type;
        Raw = raw;
    }

    /// <inheritdoc />
    public override string Type { get; }

    /// <summary>The event as it arrived.</summary>
    public JsonObject Raw { get; }
}

internal sealed class ConversationRouteEventConverter : JsonConverter<ConversationRouteEvent>
{
    public override ConversationRouteEvent Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (JsonNode.Parse(ref reader) is not JsonObject json)
        {
            throw new JsonException("A conversation event must be a JSON object.");
        }

        var type = json["type"] is JsonValue typeValue && typeValue.TryGetValue<string>(out var text) ? text : string.Empty;
        ConversationRouteEvent? routeEvent = type switch
        {
            "queued" => json.Deserialize<QueuedEvent>(options),
            "preparing" => json.Deserialize<PreparingEvent>(options),
            "admitted" => json.Deserialize<AdmittedEvent>(options),
            "started" => json.Deserialize<StartedEvent>(options),
            "ended" => json.Deserialize<EndedEvent>(options),
            _ => new UnknownRouteEvent(type, json) { Id = ReadId(json) },
        };
        return routeEvent ?? throw new JsonException($"The '{type}' event could not be read.");
    }

    public override void Write(Utf8JsonWriter writer, ConversationRouteEvent value, JsonSerializerOptions options)
    {
        if (value is UnknownRouteEvent unknown)
        {
            unknown.Raw.WriteTo(writer, options);
            return;
        }

        JsonSerializer.Serialize(writer, value, value.GetType(), options);
    }

    private static long ReadId(JsonObject json) =>
        json["id"] is JsonValue idValue && idValue.TryGetValue<long>(out var id) ? id : 0;
}
