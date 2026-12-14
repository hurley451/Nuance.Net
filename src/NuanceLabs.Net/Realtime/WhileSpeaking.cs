namespace NuanceLabs.Net.Realtime;

/// <summary>
/// What an append does to a reply the persona is giving: its <c>while_speaking</c> field.
/// </summary>
public enum WhileSpeaking
{
    /// <summary>The reply plays on as drafted; the line is read by the next one.</summary>
    Finish,

    /// <summary>The reply stops at once and a new one carries on from the line.</summary>
    Revise,
}
