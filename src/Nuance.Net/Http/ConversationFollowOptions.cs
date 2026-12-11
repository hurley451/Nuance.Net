namespace Nuance.Net;

/// <summary>
/// How <see cref="NuanceConversationClient.FollowAsync"/> polls and retries.
/// </summary>
public sealed class ConversationFollowOptions
{
    /// <summary>How long to wait before retrying a failed poll.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Consecutive failed polls after which following stops, until the room is ready.</summary>
    public int MaxConsecutiveFailuresBeforeAdmitted { get; set; } = 6;

    /// <summary>How long one poll may take; the server holds each one for up to 20 seconds.</summary>
    public TimeSpan PollTimeout { get; set; } = TimeSpan.FromSeconds(35);
}
