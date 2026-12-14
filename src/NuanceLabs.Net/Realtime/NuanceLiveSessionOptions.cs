namespace NuanceLabs.Net.Realtime;

/// <summary>
/// Settings for a <see cref="NuanceLiveSession"/>.
/// </summary>
public sealed record NuanceLiveSessionOptions
{
    /// <summary>The clock the replies to clock pings read.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>The most bytes one data packet carries; a larger event goes as a text stream.</summary>
    public int MaxPacketBytes { get; init; } = 64_000;

    /// <summary>
    /// Whether the session starts raising events as soon as it is created. When <see langword="false"/>, events
    /// received before <see cref="NuanceLiveSession.Start"/> are held and raised in order once it is called; clock
    /// pings are answered either way.
    /// </summary>
    public bool AutoStart { get; init; } = true;
}
