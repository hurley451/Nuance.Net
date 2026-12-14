namespace NuanceLabs.Net;

/// <summary>
/// The body of <c>POST /conversation</c>.
/// </summary>
public sealed record CreateConversationRequest
{
    /// <summary>The person's IANA time zone, such as <c>Europe/London</c>; UTC when left out.</summary>
    public string? Timezone { get; init; }

    /// <summary>The longest the conversation may run, in seconds; held to the service's maximum.</summary>
    public int? MaxSessionSeconds { get; init; }

    /// <summary>Where the person is, as an ISO 3166 country or subdivision code such as <c>FR</c> or <c>US-WA</c>.</summary>
    public string? EndUserRegion { get; init; }
}

/// <summary>
/// A conversation, as created or read with a session token.
/// </summary>
public sealed record ConversationResponse
{
    /// <summary>The conversation's id.</summary>
    public Guid Id { get; init; }

    /// <summary>Where the conversation is in its life.</summary>
    public ConversationStatus Status { get; init; }

    /// <summary>When it was created (UTC).</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>When its status last changed (UTC).</summary>
    public DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>
/// Where one of your organization's conversations stands.
/// </summary>
public sealed record ConversationState
{
    /// <summary>The conversation's id.</summary>
    public Guid Id { get; init; }

    /// <summary>Where the conversation is in its life.</summary>
    public ConversationStatus Status { get; init; }

    /// <summary>When it was created (UTC).</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>When the persona started it (UTC); <see langword="null"/> while it waits or joins, or when it never ran.</summary>
    public DateTimeOffset? StartedAt { get; init; }
}

/// <summary>
/// Your organization's active conversations.
/// </summary>
public sealed record ActiveConversations
{
    /// <summary>Oldest first, ones still starting included.</summary>
    public IReadOnlyList<ConversationState> Items { get; init; } = [];
}

/// <summary>
/// Where a conversation stands after it was abandoned.
/// </summary>
public sealed record QueueState
{
    /// <summary>Where the conversation is in its life.</summary>
    public ConversationStatus Status { get; init; }

    /// <summary>Time left in a connected conversation, when it has a time limit.</summary>
    public int? SecondsRemaining { get; init; }
}

/// <summary>
/// A conversation's transcript.
/// </summary>
public sealed record TranscriptResponse
{
    /// <summary>What was said, oldest first: one turn per stretch of one speaker's speech.</summary>
    public IReadOnlyList<TranscriptTurn> Turns { get; init; } = [];
}

/// <summary>
/// One speaker's stretch of speech.
/// </summary>
public sealed record TranscriptTurn
{
    /// <summary><c>user</c> for the person, <c>assistant</c> for the persona.</summary>
    public string Role { get; init; } = string.Empty;

    /// <summary>What they said.</summary>
    public string Content { get; init; } = string.Empty;

    /// <summary>When the turn starts, in seconds from the start of the recording.</summary>
    public double Start { get; init; }

    /// <summary>When the turn ends, in seconds from the start of the recording.</summary>
    public double End { get; init; }

    /// <summary>The turn's words in order.</summary>
    public IReadOnlyList<TimedWord> Words { get; init; } = [];
}

/// <summary>
/// One word of a turn.
/// </summary>
public sealed record TimedWord
{
    /// <summary>The word, as it appears in the turn's content.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Where the word starts in the turn's content, as a character index.</summary>
    public int Offset { get; init; }

    /// <summary>When the word starts, in seconds from the start of the recording.</summary>
    public double Start { get; init; }

    /// <summary>When the word ends, in seconds from the start of the recording.</summary>
    public double End { get; init; }
}
