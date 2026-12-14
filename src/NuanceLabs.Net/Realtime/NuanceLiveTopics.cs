namespace NuanceLabs.Net.Realtime;

/// <summary>
/// The data-channel topics a Nuance Live conversation uses.
/// </summary>
public static class NuanceLiveTopics
{
    /// <summary>The topic every Nuance Live event travels on, in both directions.</summary>
    public const string Events = "nuance_live";

    /// <summary>The topic of the clock pings sent before the conversation starts, and of their replies.</summary>
    public const string ClockSync = "clock-sync";
}
