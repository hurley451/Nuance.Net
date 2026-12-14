using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NuanceLabs.Net.Realtime;

/// <summary>
/// Joins the <c>message.part</c> messages a large event arrives in back into that event.
/// Feed it every message received on <see cref="NuanceLiveTopics.Events"/>, in arrival order. Not thread-safe.
/// </summary>
public sealed class MessagePartAssembler
{
    private const int MaxSeriesCharacters = 1_000_000;
    private const int MaxSeriesParts = 1_024;

    private readonly StringBuilder _text = new();
    private string? _seriesId;
    private int _nextIndex;

    /// <summary>
    /// Takes the next message received.
    /// </summary>
    /// <returns>
    /// A whole event: <paramref name="message"/> itself when it is not a part, or the event a complete series of parts
    /// carries. <see langword="null"/> while a series is still being collected, and when a part was dropped.
    /// </returns>
    /// <remarks>
    /// A message that is not a part, arriving between parts, drops the event being joined. A part out of order, or with
    /// a different <c>id</c>, drops it too; a part with index 0 starts a new one. A series of more than 1,024 parts or
    /// 1,000,000 joined characters is dropped.
    /// </remarks>
    public JsonObject? Accept(JsonObject message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (LiveJson.GetString(message, "type") != "message.part")
        {
            Reset();
            return message;
        }

        var index = LiveJson.GetInt64(message, "index");
        var count = LiveJson.GetInt64(message, "count");
        var text = LiveJson.GetString(message, "text");
        var id = LiveJson.GetString(message, "id");
        if (index != _nextIndex || (_nextIndex > 0 && id != _seriesId))
        {
            Reset();
            if (index != 0)
            {
                return null;
            }
        }

        if (text is null || count is null || index >= count || count > MaxSeriesParts
            || _text.Length + text.Length > MaxSeriesCharacters)
        {
            Reset();
            return null;
        }

        _seriesId = id;
        _text.Append(text);
        _nextIndex++;
        if (index != count - 1)
        {
            return null;
        }

        var joined = _text.ToString();
        Reset();
        try
        {
            return JsonNode.Parse(joined) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Reset()
    {
        _text.Clear();
        _seriesId = null;
        _nextIndex = 0;
    }
}
