using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace NuanceLabs.Net;

/// <summary>
/// The routes a page or app calls with a session token (<c>st_…</c>).
/// </summary>
public sealed class NuanceConversationClient
{
    private readonly NuanceHttp _http;

    /// <summary>Creates a client that sends <paramref name="sessionToken"/> with every request.</summary>
    /// <param name="httpClient">The HTTP client to send with; the caller owns it.</param>
    /// <param name="sessionToken">A session token your server minted, <c>st_…</c>.</param>
    /// <param name="options">Where the API lives; the public API when left out.</param>
    public NuanceConversationClient(HttpClient httpClient, string sessionToken, NuanceClientOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionToken);
        _http = new NuanceHttp(httpClient, sessionToken, options);
    }

    /// <summary><c>POST /conversation</c>: creates the conversation, which spends the session token.</summary>
    /// <param name="request">The conversation's settings; all left out when <see langword="null"/>.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="NuanceApiException">The API answered with an error status.</exception>
    public Task<ConversationResponse> CreateConversationAsync(CreateConversationRequest? request = null, CancellationToken ct = default) =>
        _http.SendAsync<ConversationResponse>(
            HttpMethod.Post, "conversation", NuanceHttp.JsonBody(request ?? new CreateConversationRequest()), ct);

    /// <summary><c>GET /conversation/{id}</c>: reads a conversation's current state.</summary>
    /// <param name="conversationId">The conversation's id.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="NuanceApiException">The API answered with an error status.</exception>
    public Task<ConversationResponse> GetConversationAsync(Guid conversationId, CancellationToken ct = default) =>
        _http.SendAsync<ConversationResponse>(HttpMethod.Get, $"conversation/{conversationId:D}", null, ct);

    /// <summary>
    /// <c>GET /conversation/{id}/events</c>, once: the events after <paramref name="after"/>, held open for up to 20 seconds.
    /// </summary>
    /// <param name="conversationId">The conversation's id.</param>
    /// <param name="after">The largest event id seen so far; 0 at first.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="NuanceApiException">The API answered with an error status.</exception>
    public Task<SessionEvents> GetEventsAsync(Guid conversationId, long after, CancellationToken ct = default) =>
        _http.SendAsync<SessionEvents>(
            HttpMethod.Get,
            string.Create(CultureInfo.InvariantCulture, $"conversation/{conversationId:D}/events?after={after}"),
            null,
            ct);

    /// <summary>
    /// Polls the conversation's events until it ends, which also keeps it alive. Yields events oldest first and
    /// finishes after <see cref="EndedEvent"/>. Failed polls, timeouts and 5xx answers are retried with the same
    /// <c>after</c>; until <see cref="AdmittedEvent"/> arrives, too many failures in a row stop it with the last error.
    /// </summary>
    /// <param name="conversationId">The conversation's id.</param>
    /// <param name="after">The largest event id already seen; 0 to start from the beginning.</param>
    /// <param name="options">Retry and timeout settings; the defaults when left out.</param>
    /// <param name="ct">Stops following.</param>
    /// <exception cref="NuanceApiException">The API answered with a 4xx status, or too many 5xx answers in a row.</exception>
    /// <exception cref="HttpRequestException">Too many failed polls in a row before the room was ready.</exception>
    /// <exception cref="TimeoutException">Too many polls in a row took longer than the poll timeout.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// When enumeration starts: <paramref name="options"/> has a negative retry delay, a poll timeout that is not
    /// positive, or fewer than one allowed failure.
    /// </exception>
    public async IAsyncEnumerable<ConversationRouteEvent> FollowAsync(
        Guid conversationId,
        long after = 0,
        ConversationFollowOptions? options = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        options ??= new ConversationFollowOptions();
        options.Validate();
        var admitted = false;
        var consecutiveFailures = 0;

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            SessionEvents? batch = null;
            Exception? failure = null;

            using (var pollCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                pollCancellation.CancelAfter(options.PollTimeout);
                try
                {
                    batch = await GetEventsAsync(conversationId, after, pollCancellation.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
                {
                    failure = new TimeoutException("The events request got no answer within the poll timeout.", exception);
                }
                catch (HttpRequestException exception)
                {
                    failure = exception;
                }
                catch (NuanceApiException exception) when (exception.StatusCode >= 500)
                {
                    failure = exception;
                }
            }

            if (batch is null)
            {
                consecutiveFailures++;
                if (!admitted && consecutiveFailures >= options.MaxConsecutiveFailuresBeforeAdmitted)
                {
                    ExceptionDispatchInfo.Throw(failure!);
                }

                await Task.Delay(options.RetryDelay, ct).ConfigureAwait(false);
                continue;
            }

            consecutiveFailures = 0;
            foreach (var routeEvent in batch.Events.OrderBy(e => e.Id))
            {
                after = Math.Max(after, routeEvent.Id);
                admitted |= routeEvent is AdmittedEvent;
                yield return routeEvent;
                if (routeEvent is EndedEvent)
                {
                    yield break;
                }
            }
        }
    }

    /// <summary>
    /// <c>POST /conversation/{id}/abandon</c>: gives up on a conversation that has not started, freeing its place.
    /// </summary>
    /// <param name="conversationId">The conversation's id.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="NuanceApiException">The API answered with an error status.</exception>
    public Task<QueueState> AbandonAsync(Guid conversationId, CancellationToken ct = default) =>
        _http.SendAsync<QueueState>(HttpMethod.Post, $"conversation/{conversationId:D}/abandon", NuanceHttp.EmptyBody(), ct);
}
