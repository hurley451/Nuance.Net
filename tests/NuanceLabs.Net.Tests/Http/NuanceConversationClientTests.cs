using System.Net;

namespace NuanceLabs.Net.Tests.Http;

public sealed class NuanceConversationClientTests : IDisposable
{
    private const string SessionToken = "st_test_token";
    private static readonly Guid ConversationId = Guid.Parse("6f1c2a5e-0b7d-4c8e-9a3f-2d4b6e8f0a1c");

    private readonly FakeHttpHandler _handler = new();
    private readonly HttpClient _httpClient;
    private readonly NuanceConversationClient _client;

    public NuanceConversationClientTests()
    {
        _httpClient = new HttpClient(_handler);
        _client = new NuanceConversationClient(_httpClient, SessionToken);
    }

    public void Dispose() => _httpClient.Dispose();

    private static string ConversationJson(string status) => $$"""
        {"id":"{{ConversationId}}","status":"{{status}}","created_at":"2026-12-10T12:00:00Z","updated_at":"2026-12-10T12:00:01Z"}
        """;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void ConstructorRejectsMissingSessionToken(string? sessionToken)
    {
        Assert.ThrowsAny<ArgumentException>(() => new NuanceConversationClient(_httpClient, sessionToken!));
    }

    [Fact]
    public async Task CreateConversationPostsSnakeCaseBody()
    {
        _handler.Respond(HttpStatusCode.Created, ConversationJson("created"));

        var conversation = await _client.CreateConversationAsync(new CreateConversationRequest
        {
            Timezone = "Europe/London",
            MaxSessionSeconds = 300,
            EndUserRegion = "US-WA",
        });

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://api.nuancelabs.ai/conversation", sent.Uri.ToString());
        Assert.Equal("Bearer " + SessionToken, sent.Authorization);
        Assert.Equal("application/json", sent.ContentType);
        Assert.Equal("""{"timezone":"Europe/London","max_session_seconds":300,"end_user_region":"US-WA"}""", sent.Body);
        Assert.Equal(ConversationId, conversation.Id);
        Assert.Equal(ConversationStatus.Created, conversation.Status);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 12, 0, 1, TimeSpan.Zero), conversation.UpdatedAt);
        Assert.Null(_httpClient.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public async Task CreateConversationWithoutRequestSendsEmptyObject()
    {
        _handler.Respond(HttpStatusCode.Created, ConversationJson("created"));

        await _client.CreateConversationAsync();

        Assert.Equal("{}", _handler.Requests[0].Body);
    }

    [Fact]
    public async Task GetConversationReadsUnknownStatus()
    {
        _handler.Respond(HttpStatusCode.OK, ConversationJson("teleported"));

        var conversation = await _client.GetConversationAsync(ConversationId);

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal($"https://api.nuancelabs.ai/conversation/{ConversationId}", sent.Uri.ToString());
        Assert.Equal("Bearer " + SessionToken, sent.Authorization);
        Assert.Equal(ConversationStatus.Unknown, conversation.Status);
    }

    [Fact]
    public async Task GetEventsReadsEveryEventType()
    {
        _handler.Respond(HttpStatusCode.OK, """
            {"events":[
              {"type":"queued","id":1,"position":0,"estimated_wait_seconds":12},
              {"type":"preparing","id":1792529097555620},
              {"type":"admitted","id":1792529097555621,"livekit_url":"wss://room.example.test","token":"lk_secret"},
              {"type":"started","id":1792529097555622,"seconds_remaining":null},
              {"type":"ended","id":1792529097555623,"reason":"time_limit"},
              {"id":1792529097555624,"type":"mystery","extra":true}
            ]}
            """);

        var events = (await _client.GetEventsAsync(ConversationId, 0)).Events;

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal($"https://api.nuancelabs.ai/conversation/{ConversationId}/events?after=0", sent.Uri.ToString());
        Assert.Equal("Bearer " + SessionToken, sent.Authorization);
        Assert.Equal(6, events.Count);
        var queued = Assert.IsType<QueuedEvent>(events[0]);
        Assert.Equal(0, queued.Position);
        Assert.Equal(12, queued.EstimatedWaitSeconds);
        Assert.Equal(1792529097555620, Assert.IsType<PreparingEvent>(events[1]).Id);
        var admitted = Assert.IsType<AdmittedEvent>(events[2]);
        Assert.Equal("admitted", admitted.Type);
        Assert.Equal("wss://room.example.test", admitted.LivekitUrl);
        Assert.Equal("lk_secret", admitted.Token);
        Assert.Equal("lk_secret", admitted.ToJoinInfo().Token);
        Assert.Equal("wss://room.example.test", admitted.ToJoinInfo().LiveKitUrl);
        Assert.DoesNotContain("lk_secret", admitted.ToString(), StringComparison.Ordinal);
        Assert.Null(Assert.IsType<StartedEvent>(events[3]).SecondsRemaining);
        Assert.Equal("time_limit", Assert.IsType<EndedEvent>(events[4]).Reason);
        var unknown = Assert.IsType<UnknownRouteEvent>(events[5]);
        Assert.Equal("mystery", unknown.Type);
        Assert.Equal(1792529097555624, unknown.Id);
        Assert.True(unknown.Raw["extra"]!.GetValue<bool>());
    }

    [Fact]
    public async Task AbandonPostsWithZeroContentLength()
    {
        _handler.Respond(HttpStatusCode.OK, """{"status":"ended","seconds_remaining":null}""");

        var state = await _client.AbandonAsync(ConversationId);

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal($"https://api.nuancelabs.ai/conversation/{ConversationId}/abandon", sent.Uri.ToString());
        Assert.Equal("Bearer " + SessionToken, sent.Authorization);
        Assert.Equal(0, sent.ContentLength);
        Assert.Equal(ConversationStatus.Ended, state.Status);
        Assert.Null(state.SecondsRemaining);
    }
}
