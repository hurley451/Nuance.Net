namespace NuanceLabs.Net;

/// <summary>
/// What your organization's API keys may use, and have used today.
/// </summary>
public sealed record Usage
{
    /// <summary>Your organization's limits.</summary>
    public ApiLimits Limits { get; init; } = new();

    /// <summary>Today's credits (UTC).</summary>
    public Credits Credits { get; init; } = new();

    /// <summary>Credits beyond each day's, used once today's are spent; 0 when there are none.</summary>
    public long CreditBalance { get; init; }

    /// <summary>What your API keys can spend now: today's credits left plus the credit balance.</summary>
    public long AvailableCredits { get; init; }

    /// <summary>Conversations your API keys hold active now, ones still starting included.</summary>
    public int ActiveSessions { get; init; }
}

/// <summary>
/// What your organization's API keys may use.
/// </summary>
public sealed record ApiLimits
{
    /// <summary>Conversations your API keys may hold active at once.</summary>
    public int ConcurrentSessions { get; init; }

    /// <summary>Credits your API keys may spend in a UTC day.</summary>
    public long DailyCredits { get; init; }

    /// <summary>Live API keys your organization may hold at once.</summary>
    public int ApiKeys { get; init; }

    /// <summary>Conversations your API keys may start, and session tokens they may mint, in any hour.</summary>
    public int HourlyConversations { get; init; }
}

/// <summary>
/// Your organization's credits today (UTC).
/// </summary>
public sealed record Credits
{
    /// <summary>Spent today, conversations still running included.</summary>
    public long Used { get; init; }

    /// <summary>Today's allowance less what is spent; below zero when a conversation ran past it.</summary>
    public long Remaining { get; init; }

    /// <summary>When the next day's allowance replaces what is left (UTC).</summary>
    public DateTimeOffset RenewsAt { get; init; }
}
