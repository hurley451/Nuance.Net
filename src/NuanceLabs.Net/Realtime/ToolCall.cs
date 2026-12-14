using System.Text.Json;
using System.Text.Json.Nodes;

namespace NuanceLabs.Net.Realtime;

/// <summary>
/// One call of one of the app's tools. Answer every call with <see cref="NuanceLiveSession.SendToolResultAsync"/>.
/// </summary>
public sealed class ToolCall
{
    /// <summary>Creates a call, for tests and for hosts that receive tool calls some other way.</summary>
    /// <param name="callId">The call's id.</param>
    /// <param name="name">The tool's name.</param>
    /// <param name="argumentsJson">The arguments as a JSON string; parsed into <see cref="Arguments"/> when it is an object.</param>
    /// <param name="delegationId">The tool request the call belongs to.</param>
    public ToolCall(string callId, string name, string argumentsJson, string delegationId)
    {
        ArgumentException.ThrowIfNullOrEmpty(callId);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(argumentsJson);
        ArgumentNullException.ThrowIfNull(delegationId);
        CallId = callId;
        Name = name;
        ArgumentsJson = argumentsJson;
        DelegationId = delegationId;
        Arguments = ParseArguments(argumentsJson);
    }

    /// <summary>The call's id, which its result names.</summary>
    public string CallId { get; }

    /// <summary>The tool's name, as the app listed it.</summary>
    public string Name { get; }

    /// <summary>The arguments as the persona wrote them: a JSON string.</summary>
    public string ArgumentsJson { get; }

    /// <summary>
    /// The arguments parsed from <see cref="ArgumentsJson"/>, or <see langword="null"/> when that is not a JSON object.
    /// The persona chooses them: check them before use.
    /// </summary>
    public JsonObject? Arguments { get; }

    /// <summary>The tool request the call belongs to.</summary>
    public string DelegationId { get; }

    internal static ToolCall? FromItem(JsonObject? item, string delegationId)
    {
        if (LiveJson.GetString(item, "type") != "function_call")
        {
            return null;
        }

        var callId = LiveJson.GetString(item, "call_id");
        if (string.IsNullOrEmpty(callId))
        {
            return null;
        }

        return new ToolCall(
            callId,
            LiveJson.GetString(item, "name") ?? string.Empty,
            LiveJson.GetString(item, "arguments") ?? string.Empty,
            delegationId);
    }

    private static JsonObject? ParseArguments(string argumentsJson)
    {
        try
        {
            return JsonNode.Parse(argumentsJson) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
