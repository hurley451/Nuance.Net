using System.Globalization;
using System.Text.Json.Serialization;
using NuanceLabs.Net.Tools;

namespace NuanceLabs.Net;

/// <summary>
/// The body of <c>POST /session-tokens</c>: what the conversation the token creates will be, and who it is for.
/// </summary>
public sealed record CreateSessionTokenRequest
{
    /// <summary>Who the persona is; left out for the default personality.</summary>
    public PersonalityChoice? Personality { get; init; }

    /// <summary>Your own id for the person the conversation is for; letters, digits and <c>_ . : -</c>, up to 128 characters.</summary>
    public string? EndUserId { get; init; }

    /// <summary><c>nuance_live</c>, the default.</summary>
    public string? Interface { get; init; }

    /// <summary>The session's own settings.</summary>
    public InterfaceSetup? InterfaceSetup { get; init; }

    /// <summary>How much the persona's face and head move, from 0 to 2; left out for 1.</summary>
    public double? Expressiveness { get; init; }
}

/// <summary>
/// Who the persona is in a conversation.
/// </summary>
public sealed record PersonalityChoice
{
    /// <summary>Your own prompt, in plain text; 1 to 64,000 characters.</summary>
    public string? SystemPrompt { get; init; }

    /// <summary>Who the persona looks and sounds like; see <see cref="Personas"/>. Left out, <c>sam</c>.</summary>
    public string? PersonaId { get; init; }
}

/// <summary>
/// The persona ids you can send in <see cref="PersonalityChoice.PersonaId"/>.
/// </summary>
public static class Personas
{
    /// <summary>The <c>sam</c> persona, the default.</summary>
    public const string Sam = "sam";

    /// <summary>The <c>sonia</c> persona.</summary>
    public const string Sonia = "sonia";

    /// <summary>The <c>mira</c> persona.</summary>
    public const string Mira = "mira";
}

/// <summary>
/// A Nuance Live session's own settings.
/// </summary>
public sealed record InterfaceSetup
{
    /// <summary>Who does the work the persona hands off.</summary>
    public Delegation? Delegation { get; init; }

    /// <summary>The user's camera.</summary>
    public InterfaceVideo? Video { get; init; }

    /// <summary>The persona's own tools, each on or off.</summary>
    public RuntimeTools? RuntimeTools { get; init; }
}

/// <summary>
/// Who does the work the persona hands off. Create one with <see cref="Client"/>, <see cref="None"/> or
/// <see cref="ForResponses"/>.
/// </summary>
public sealed record Delegation
{
    /// <summary><c>client</c>, <c>responses</c> or <c>none</c>.</summary>
    public required string Type { get; init; }

    /// <summary>The backend settings when <see cref="Type"/> is <c>responses</c>.</summary>
    public ResponsesDelegation? Responses { get; init; }

    /// <summary>The persona has none of your tools and tells your page what the user asks for. The default.</summary>
    public static Delegation Client() => new() { Type = "client" };

    /// <summary>No tools of yours at all.</summary>
    public static Delegation None() => new() { Type = "none" };

    /// <summary>The persona calls your tools itself.</summary>
    /// <param name="responses">The tools and the instructions for using them.</param>
    public static Delegation ForResponses(ResponsesDelegation responses)
    {
        ArgumentNullException.ThrowIfNull(responses);
        return new() { Type = "responses", Responses = responses };
    }
}

/// <summary>
/// The backend that calls your tools, under <c>interface_setup.delegation.responses</c>.
/// </summary>
public sealed record ResponsesDelegation
{
    /// <summary>Any non-empty name; required by the API.</summary>
    public string Model { get; init; } = "default";

    /// <summary>How to use each tool and how to answer with what comes back; up to 65,536 characters.</summary>
    public string? Instructions { get; init; }

    /// <summary>Your tools; up to 128 listed, 16 run.</summary>
    public IReadOnlyList<NuanceTool> Tools { get; init; } = [];

    /// <summary>Fields this SDK does not model yet, sent as they are.</summary>
    [JsonExtensionData]
    public IDictionary<string, object?>? AdditionalProperties { get; init; }
}

/// <summary>
/// The user's camera in a Nuance Live session.
/// </summary>
public sealed record InterfaceVideo
{
    /// <summary>The camera your page or app publishes.</summary>
    public VideoInput? Input { get; init; }
}

/// <summary>
/// The camera input settings.
/// </summary>
public sealed record VideoInput
{
    /// <summary><see langword="false"/> keeps the persona from using the camera. Left out, it uses it.</summary>
    public bool? Camera { get; init; }
}

/// <summary>
/// The persona's own tools, each on or off; left out for its default.
/// </summary>
public sealed record RuntimeTools
{
    /// <summary>The persona may choose to stay silent. On by default.</summary>
    public bool? StayQuiet { get; init; }

    /// <summary>The persona may end the call after saying goodbye. Off by default.</summary>
    public bool? EndCall { get; init; }

    /// <summary>The persona may check how long the call has run. Off by default.</summary>
    public bool? CallTime { get; init; }
}

/// <summary>
/// A session token to hand to your page or app.
/// </summary>
public sealed record SessionTokenResponse
{
    /// <summary>The session token, <c>st_…</c>.</summary>
    public string Token { get; init; } = string.Empty;

    /// <summary>When the token stops being able to start a conversation (UTC).</summary>
    public DateTimeOffset ExpiresAt { get; init; }

    /// <summary>What to change in how you mint tokens; empty when nothing.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"SessionTokenResponse {{ ExpiresAt = {ExpiresAt:O}, Warnings = {Warnings.Count} }}");
}
