using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NuanceLabs.Net.Realtime;

internal static class LiveJson
{
    private static readonly JsonSerializerOptions WriteOptions = CreateWriteOptions();

    public static string Serialize(JsonNode node) => node.ToJsonString(WriteOptions);

    public static string? GetString(JsonObject? json, string name) =>
        json?[name] is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    public static long? GetInt64(JsonObject? json, string name)
    {
        var value = GetNumber(json, name);
        if (value is null)
        {
            return null;
        }

        if (value.TryGetValue<long>(out var number))
        {
            return number;
        }

        return value.TryGetValue<int>(out var small) ? small : null;
    }

    public static double? GetDouble(JsonObject? json, string name)
    {
        var value = GetNumber(json, name);
        if (value is null)
        {
            return null;
        }

        if (value.TryGetValue<double>(out var number))
        {
            return number;
        }

        return GetInt64(json, name);
    }

    public static double ToUnixSeconds(DateTimeOffset time) => (time - DateTimeOffset.UnixEpoch).TotalSeconds;

    private static JsonValue? GetNumber(JsonObject? json, string name) =>
        json?[name] is JsonValue value && value.GetValueKind() == JsonValueKind.Number ? value : null;

    // Escapes only what JSON requires, so sizes match the JSON a browser client would send.
    private static JsonSerializerOptions CreateWriteOptions()
    {
        var options = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = false,
        };
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
