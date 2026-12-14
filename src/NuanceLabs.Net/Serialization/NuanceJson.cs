using System.Text.Json;
using System.Text.Json.Serialization;

namespace NuanceLabs.Net.Serialization;

/// <summary>
/// JSON settings shared by every Nuance wire type: snake_case names, nulls left out.
/// </summary>
public static class NuanceJson
{
    /// <summary>
    /// The serializer options the SDK reads and writes the API's JSON with.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DictionaryKeyPolicy = null,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false,
        };
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
