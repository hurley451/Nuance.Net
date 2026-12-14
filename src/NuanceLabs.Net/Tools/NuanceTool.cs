using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace NuanceLabs.Net.Tools;

/// <summary>
/// One of your tools, as listed in <c>interface_setup.delegation.responses.tools</c> and in <c>session.update</c>.
/// </summary>
public sealed record NuanceTool
{
    /// <summary>Always <c>function</c>.</summary>
    public string Type { get; init; } = "function";

    /// <summary>Letters, digits, <c>_</c> and <c>-</c>, up to 64 characters.</summary>
    public required string Name { get; init; }

    /// <summary>When the persona should use the tool; up to 2,000 characters.</summary>
    public required string Description { get; init; }

    /// <summary>JSON Schema of the arguments; up to 16,000 characters as compact JSON.</summary>
    public required JsonObject Parameters { get; init; }

    /// <summary>MCP-style behaviour hints; up to 2,000 characters as compact JSON.</summary>
    public ToolAnnotations? Annotations { get; init; }

    /// <summary>Confirmation and safety-resource settings.</summary>
    public ToolPolicy? Policy { get; init; }

    /// <summary>Fields this SDK does not model yet, sent as they are.</summary>
    [JsonExtensionData]
    public IDictionary<string, object?>? AdditionalProperties { get; init; }
}

/// <summary>
/// Tool hints borrowed from the Model Context Protocol. Nuance uses them to avoid doing an action twice.
/// </summary>
public sealed record ToolAnnotations
{
    /// <summary>A short display title.</summary>
    public string? Title { get; init; }

    /// <summary>The tool only reads.</summary>
    [JsonPropertyName("readOnlyHint")]
    public bool? ReadOnlyHint { get; init; }

    /// <summary>The tool changes something; the persona calls it at most once per request with the same arguments.</summary>
    [JsonPropertyName("destructiveHint")]
    public bool? DestructiveHint { get; init; }

    /// <summary>Calling the tool again with the same arguments has no further effect.</summary>
    [JsonPropertyName("idempotentHint")]
    public bool? IdempotentHint { get; init; }

    /// <summary>The tool reaches outside your own systems.</summary>
    [JsonPropertyName("openWorldHint")]
    public bool? OpenWorldHint { get; init; }
}

/// <summary>
/// A tool's <c>policy</c> settings.
/// </summary>
public sealed record ToolPolicy
{
    /// <summary>The persona checks with the user and calls the tool only after a clear yes.</summary>
    public bool? Confirm { get; init; }

    /// <summary>The tool gives a crisis or safety resource, which the persona passes on at once.</summary>
    public bool? SafetyResource { get; init; }
}
