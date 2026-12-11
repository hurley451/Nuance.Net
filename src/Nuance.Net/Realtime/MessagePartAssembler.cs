using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nuance.Net.Realtime;

/// <summary>
/// Joins the <c>message.part</c> messages a large event arrives in back into that event.
/// Feed it every message received on <see cref="NuanceLiveTopics.Events"/>, in arrival order. Not thread-safe.
/// </summary>
public sealed class MessagePartAssembler
{
    private readonly StringBuilder _text = new();
    private int _nextIndex;

    /// <summary>
    /// Takes the next message received.
    /// </summary>
    /// <returns>
    /// A whole event: <paramref name="message"/> itself when it is not a part, or the event a complete series of parts
    /// carries. <see langword="null"/> while a series is still being collected, and when a part was dropped.
    /// </returns>
    /// <remarks>
    /// A message that is not a part, arriving between parts, drops the event being joined.
    /// A part out of order drops it too; a part with index 0 starts a new one.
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
        if (index != _nextIndex)
        {
            Reset();
            if (index != 0)
            {
                return null;
            }
        }

        if (text is null || count is null || index >= count)
        {
            Reset();
            return null;
        }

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
        _nextIndex = 0;
    }
}
