using NuanceLabs.Net.Realtime.Transport;

namespace NuanceLabs.Net.Realtime;

/// <summary>
/// Settings for a <see cref="NuanceLiveConversation"/>.
/// </summary>
public sealed class NuanceLiveConversationOptions
{
    /// <summary>The conversation's settings; all left out when <see langword="null"/>.</summary>
    public CreateConversationRequest? Request { get; init; }

    /// <summary>How the conversation's events are polled; the defaults when <see langword="null"/>.</summary>
    public ConversationFollowOptions? Follow { get; init; }

    /// <summary>Settings for the session over the joined room; the defaults when <see langword="null"/>.</summary>
    public NuanceLiveSessionOptions? Session { get; init; }

    /// <summary>How long hanging up may take when the run is stopped after the room was joined.</summary>
    public TimeSpan HangUpTimeout { get; init; } = TimeSpan.FromSeconds(5);
}

/// <summary>
/// Runs one conversation from a session token: creates it, follows its events, joins the room when it is admitted,
/// runs a <see cref="NuanceLiveSession"/> over the room, and returns when the conversation ends.
/// </summary>
public sealed class NuanceLiveConversation
{
    private readonly NuanceConversationClient _client;
    private readonly IRoomConnector _connector;
    private readonly NuanceLiveConversationOptions _options;
    private int _started;

    /// <summary>Creates a conversation runner; nothing is sent until <see cref="RunAsync"/>.</summary>
    /// <param name="client">The client holding the session token.</param>
    /// <param name="connector">Joins the room once the conversation is admitted.</param>
    /// <param name="options">Settings; the defaults when left out.</param>
    public NuanceLiveConversation(
        NuanceConversationClient client, IRoomConnector connector, NuanceLiveConversationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(connector);
        _client = client;
        _connector = connector;
        _options = options ?? new NuanceLiveConversationOptions();
    }

    /// <summary>Raised for every conversation event, in order, on the thread running <see cref="RunAsync"/>.</summary>
    public event EventHandler<ConversationRouteEvent>? RouteEventReceived;

    /// <summary>
    /// Called with the session and the joined room as soon as the room is joined, before the session raises any event
    /// and before the next conversation event is read. Set the session's handlers and publish the microphone here.
    /// The session and the room are disposed when the run ends.
    /// </summary>
    /// <remarks>
    /// The session starts only after this returns: awaiting <see cref="NuanceLiveSession.Started"/> here never
    /// completes, and sending, such as <see cref="NuanceLiveSession.SetToolsAsync"/>, throws. Send from an
    /// <see cref="NuanceLiveSession.EventReceived"/> handler for <see cref="SessionStartedEvent"/>, or from a task that
    /// awaits <see cref="NuanceLiveSession.Started"/> without being awaited here.
    /// </remarks>
    public Func<NuanceLiveSession, IRoomTransport, CancellationToken, Task>? SessionReady { get; set; }

    /// <summary>The conversation's id once it is created.</summary>
    public Guid? ConversationId { get; private set; }

    /// <summary>
    /// Runs the conversation once. Returns its <see cref="EndedEvent"/>, or <see langword="null"/> when the events
    /// stopped without one. If the run fails or is cancelled before the room is joined, the conversation is
    /// abandoned; after the room is joined, the session hangs up and the room is left.
    /// </summary>
    /// <param name="ct">Stops the run.</param>
    /// <exception cref="InvalidOperationException">The conversation was already run.</exception>
    /// <exception cref="NuanceApiException">The API answered with an error status.</exception>
    public async Task<EndedEvent?> RunAsync(CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            throw new InvalidOperationException("A conversation runs once.");
        }

        var created = await _client.CreateConversationAsync(_options.Request, ct).ConfigureAwait(false);
        ConversationId = created.Id;

        IRoomTransport? transport = null;
        NuanceLiveSession? session = null;
        var ended = false;
        try
        {
            await foreach (var routeEvent in _client.FollowAsync(created.Id, 0, _options.Follow, ct).ConfigureAwait(false))
            {
                RouteEventReceived?.Invoke(this, routeEvent);
                if (routeEvent is AdmittedEvent admitted && transport is null)
                {
                    transport = await _connector.ConnectAsync(admitted.ToJoinInfo(), ct).ConfigureAwait(false);
                    session = new NuanceLiveSession(transport, HeldSessionOptions(_options.Session));
                    if (SessionReady is { } ready)
                    {
                        await ready(session, transport, ct).ConfigureAwait(false);
                    }

                    session.Start();
                }
                else if (routeEvent is EndedEvent endedEvent)
                {
                    ended = true;
                    return endedEvent;
                }
            }

            ended = true;
            return null;
        }
        catch when (transport is null)
        {
            await TryAbandonAsync(created.Id).ConfigureAwait(false);
            throw;
        }
        finally
        {
            await LeaveAsync(transport, session, hangUp: !ended).ConfigureAwait(false);
        }
    }

    private static NuanceLiveSessionOptions HeldSessionOptions(NuanceLiveSessionOptions? options) =>
        (options ?? new NuanceLiveSessionOptions()) with { AutoStart = false };

    private async Task TryAbandonAsync(Guid conversationId)
    {
        try
        {
            using var timeout = new CancellationTokenSource(_options.HangUpTimeout);
            await _client.AbandonAsync(conversationId, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is NuanceApiException or HttpRequestException or OperationCanceledException)
        {
        }
    }

    private async Task LeaveAsync(IRoomTransport? transport, NuanceLiveSession? session, bool hangUp)
    {
        if (session is not null)
        {
            if (hangUp)
            {
                await BestEffortAsync(async () =>
                {
                    using var timeout = new CancellationTokenSource(_options.HangUpTimeout);
                    await session.CloseAsync(timeout.Token).ConfigureAwait(false);
                }).ConfigureAwait(false);
            }

            await BestEffortAsync(() => session.DisposeAsync().AsTask()).ConfigureAwait(false);
        }

        if (transport is not null)
        {
            await BestEffortAsync(async () =>
            {
                using var timeout = new CancellationTokenSource(_options.HangUpTimeout);
                await transport.DisconnectAsync(timeout.Token).ConfigureAwait(false);
            }).ConfigureAwait(false);
            await BestEffortAsync(() => transport.DisposeAsync().AsTask()).ConfigureAwait(false);
        }
    }

    private static async Task BestEffortAsync(Func<Task> cleanup)
    {
        try
        {
            await cleanup().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Leaving is best effort; a failure here must not hide how the run ended.
        }
    }
}
