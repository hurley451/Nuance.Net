using System.Text.Json;
using System.Text.Json.Serialization;

namespace NuanceLabs.Net;

/// <summary>
/// Where a conversation is in its life.
/// </summary>
[JsonConverter(typeof(ConversationStatusConverter))]
public enum ConversationStatus
{
    /// <summary>A status this SDK does not know yet.</summary>
    Unknown,

    /// <summary><c>created</c>: no runtime is held for it yet.</summary>
    Created,

    /// <summary><c>ready</c>: no runtime is held for it yet.</summary>
    Ready,

    /// <summary><c>queued</c>: no runtime is held for it yet.</summary>
    Queued,

    /// <summary><c>admitted</c>: a runtime is held for it.</summary>
    Admitted,

    /// <summary><c>connecting</c>: the page or app is joining.</summary>
    Connecting,

    /// <summary><c>connected</c>: the page or app has joined.</summary>
    Connected,

    /// <summary><c>ended</c>: it is over.</summary>
    Ended,

    /// <summary><c>failed</c>: it ended without running.</summary>
    Failed,

    /// <summary><c>expired</c>: it ended without running.</summary>
    Expired,
}

internal sealed class ConversationStatusConverter : JsonConverter<ConversationStatus>
{
    public override ConversationStatus Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            reader.Skip();
            return ConversationStatus.Unknown;
        }

        return reader.GetString() switch
        {
            "created" => ConversationStatus.Created,
            "ready" => ConversationStatus.Ready,
            "queued" => ConversationStatus.Queued,
            "admitted" => ConversationStatus.Admitted,
            "connecting" => ConversationStatus.Connecting,
            "connected" => ConversationStatus.Connected,
            "ended" => ConversationStatus.Ended,
            "failed" => ConversationStatus.Failed,
            "expired" => ConversationStatus.Expired,
            _ => ConversationStatus.Unknown,
        };
    }

    public override void Write(Utf8JsonWriter writer, ConversationStatus value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value switch
        {
            ConversationStatus.Created => "created",
            ConversationStatus.Ready => "ready",
            ConversationStatus.Queued => "queued",
            ConversationStatus.Admitted => "admitted",
            ConversationStatus.Connecting => "connecting",
            ConversationStatus.Connected => "connected",
            ConversationStatus.Ended => "ended",
            ConversationStatus.Failed => "failed",
            ConversationStatus.Expired => "expired",
            _ => "unknown",
        });
    }
}
