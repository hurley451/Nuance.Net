namespace Nuance.Net.Realtime;

/// <summary>
/// Settings for a <see cref="NuanceLiveSession"/>.
/// </summary>
public sealed class NuanceLiveSessionOptions
{
    /// <summary>The clock the replies to clock pings read.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>The most bytes one data packet carries; a larger event goes as a text stream.</summary>
    public int MaxPacketBytes { get; init; } = 64_000;
}
