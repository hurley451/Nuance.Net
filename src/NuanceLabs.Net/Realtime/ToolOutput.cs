using System.Text.Json.Nodes;

namespace NuanceLabs.Net.Realtime;

/// <summary>
/// A tool call's result: text, a JSON value, or text and images.
/// </summary>
public sealed class ToolOutput
{
    internal const int MaxLength = 24_000;
    internal const int MaxImages = 4;

    private readonly JsonNode _wire;

    private ToolOutput(JsonNode wire, int length, int imageCount)
    {
        _wire = wire;
        Length = length;
        ImageCount = imageCount;
    }

    internal int Length { get; }

    internal int ImageCount { get; }

    /// <summary>A text result.</summary>
    public static ToolOutput Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new ToolOutput(JsonValue.Create(text), text.Length, 0);
    }

    /// <summary>A JSON result, sent as its compact JSON text.</summary>
    public static ToolOutput Json(JsonNode json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var text = LiveJson.Serialize(json);
        return new ToolOutput(JsonValue.Create(text), text.Length, 0);
    }

    /// <summary>
    /// A failed call: <c>{"error":{"message":…}}</c>. The persona may try again, or tell the user the message.
    /// </summary>
    public static ToolOutput Error(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return Json(new JsonObject { ["error"] = new JsonObject { ["message"] = message } });
    }

    /// <summary>A result of text and image parts, sent as an array.</summary>
    public static ToolOutput Parts(params ToolOutputPart[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);

        var array = new JsonArray();
        var length = 0;
        var images = 0;
        foreach (var part in parts)
        {
            if (part is null)
            {
                throw new ArgumentException("A part is null.", nameof(parts));
            }

            array.Add(part.ToJson());
            length += part.TextLength;
            images += part.IsImage ? 1 : 0;
        }

        return new ToolOutput(array, length, images);
    }

    internal JsonNode ToWire() => _wire.DeepClone();

    internal void EnsureWithinLimits(string paramName)
    {
        if (Length > MaxLength)
        {
            throw new ArgumentException($"A tool result's output is limited to {MaxLength} characters; this one has {Length}.", paramName);
        }

        if (ImageCount > MaxImages)
        {
            throw new ArgumentException($"A tool result is limited to {MaxImages} images; this one has {ImageCount}.", paramName);
        }
    }
}

/// <summary>
/// One part of a <see cref="ToolOutput.Parts"/> result.
/// </summary>
public sealed class ToolOutputPart
{
    private readonly JsonObject _json;

    private ToolOutputPart(JsonObject json, int textLength, bool isImage)
    {
        _json = json;
        TextLength = textLength;
        IsImage = isImage;
    }

    internal int TextLength { get; }

    internal bool IsImage { get; }

    /// <summary>A text part: <c>{"type":"input_text","text":…}</c>.</summary>
    public static ToolOutputPart Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new ToolOutputPart(new JsonObject { ["type"] = "input_text", ["text"] = text }, text.Length, false);
    }

    /// <summary>
    /// An image part: <c>{"type":"input_image","image_url":…}</c>, given as a base64 <c>data:</c> URL of a JPEG or PNG.
    /// </summary>
    public static ToolOutputPart Image(string dataUrl)
    {
        ArgumentNullException.ThrowIfNull(dataUrl);
        return new ToolOutputPart(new JsonObject { ["type"] = "input_image", ["image_url"] = dataUrl }, 0, true);
    }

    internal JsonObject ToJson() => (JsonObject)_json.DeepClone();
}
