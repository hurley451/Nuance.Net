namespace NuanceLabs.Net;

/// <summary>
/// The routes your server calls with an API key (<c>nk_…</c>). Never use an API key from a page or app.
/// </summary>
public sealed class NuanceServerClient
{
    private readonly NuanceHttp _http;

    /// <summary>Creates a client that sends <paramref name="apiKey"/> with every request.</summary>
    /// <param name="httpClient">The HTTP client to send with; the caller owns it.</param>
    /// <param name="apiKey">Your organization's API key, <c>nk_…</c>.</param>
    /// <param name="options">Where the API lives; the public API when left out.</param>
    public NuanceServerClient(HttpClient httpClient, string apiKey, NuanceClientOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        _http = new NuanceHttp(httpClient, apiKey, options);
    }

    /// <summary><c>POST /session-tokens</c>: mints a session token for one conversation.</summary>
    /// <param name="request">What the conversation will be, and who it is for.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="NuanceApiException">The API answered with an error status.</exception>
    public Task<SessionTokenResponse> CreateSessionTokenAsync(CreateSessionTokenRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _http.SendAsync<SessionTokenResponse>(HttpMethod.Post, "session-tokens", NuanceHttp.JsonBody(request), ct);
    }

    /// <summary><c>GET /conversation/{id}/transcript</c>: what was said, or <see langword="null"/> until it is ready.</summary>
    /// <param name="conversationId">The conversation's id.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="NuanceApiException">The API answered with an error status.</exception>
    public Task<TranscriptResponse?> GetTranscriptAsync(Guid conversationId, CancellationToken ct = default) =>
        _http.SendAllowingNullAsync<TranscriptResponse>(HttpMethod.Get, $"conversation/{conversationId:D}/transcript", null, ct);

    /// <summary><c>GET /conversations/active</c>: your organization's active conversations, oldest first.</summary>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="NuanceApiException">The API answered with an error status.</exception>
    public Task<ActiveConversations> ListActiveConversationsAsync(CancellationToken ct = default) =>
        _http.SendAsync<ActiveConversations>(HttpMethod.Get, "conversations/active", null, ct);

    /// <summary><c>POST /conversation/{id}/end</c>: ends one of your organization's conversations.</summary>
    /// <param name="conversationId">The conversation's id.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The conversation as it stands; a running one can still say <see cref="ConversationStatus.Connected"/>.</returns>
    /// <exception cref="NuanceApiException">The API answered with an error status.</exception>
    public Task<ConversationState> EndConversationAsync(Guid conversationId, CancellationToken ct = default) =>
        _http.SendAsync<ConversationState>(HttpMethod.Post, $"conversation/{conversationId:D}/end", NuanceHttp.EmptyBody(), ct);

    /// <summary><c>GET /usage</c>: your limits, today's credits and active conversations.</summary>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="NuanceApiException">The API answered with an error status.</exception>
    public Task<Usage> GetUsageAsync(CancellationToken ct = default) =>
        _http.SendAsync<Usage>(HttpMethod.Get, "usage", null, ct);
}
