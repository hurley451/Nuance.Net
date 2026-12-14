using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using NuanceLabs.Net.Serialization;
using NuanceLabs.Net.Tools;

namespace NuanceLabs.Net.Tests.Http;

public sealed class NuanceServerClientTests : IDisposable
{
    private const string ApiKey = "nk_test_key";
    private static readonly Guid ConversationId = Guid.Parse("6f1c2a5e-0b7d-4c8e-9a3f-2d4b6e8f0a1c");

    private readonly FakeHttpHandler _handler = new();
    private readonly HttpClient _httpClient;
    private readonly NuanceServerClient _client;

    public NuanceServerClientTests()
    {
        _httpClient = new HttpClient(_handler);
        _client = new NuanceServerClient(_httpClient, ApiKey);
    }

    public void Dispose() => _httpClient.Dispose();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ConstructorRejectsMissingApiKey(string? apiKey)
    {
        Assert.ThrowsAny<ArgumentException>(() => new NuanceServerClient(_httpClient, apiKey!));
    }

    [Fact]
    public async Task CreateSessionTokenPostsSnakeCaseBodyWithoutNulls()
    {
        _handler.Respond(HttpStatusCode.Created, """
            {"token":"st_secret","expires_at":"2026-12-10T12:01:00Z","warnings":["no end_user_id"]}
            """);
        var request = new CreateSessionTokenRequest
        {
            Personality = new PersonalityChoice { SystemPrompt = "You are Sam.", PersonaId = Personas.Sonia },
            EndUserId = "user-1",
            InterfaceSetup = new InterfaceSetup
            {
                Delegation = Delegation.ForResponses(new ResponsesDelegation
                {
                    Instructions = "Use book for bookings.",
                    Tools =
                    [
                        new NuanceTool
                        {
                            Name = "book",
                            Description = "Books a table.",
                            Parameters = new JsonObject { ["type"] = "object" },
                            Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = true },
                            Policy = new ToolPolicy { Confirm = true },
                        },
                    ],
                }),
                Video = new InterfaceVideo { Input = new VideoInput { Camera = false } },
                RuntimeTools = new RuntimeTools { EndCall = true },
            },
            Expressiveness = 1.5,
        };

        var response = await _client.CreateSessionTokenAsync(request);

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://api.nuancelabs.ai/session-tokens", sent.Uri.ToString());
        Assert.Equal("Bearer " + ApiKey, sent.Authorization);
        Assert.Equal("application/json", sent.ContentType);
        AssertJsonEqual("""
            {
              "personality": { "system_prompt": "You are Sam.", "persona_id": "sonia" },
              "end_user_id": "user-1",
              "interface_setup": {
                "delegation": {
                  "type": "responses",
                  "responses": {
                    "model": "default",
                    "instructions": "Use book for bookings.",
                    "tools": [{
                      "type": "function",
                      "name": "book",
                      "description": "Books a table.",
                      "parameters": { "type": "object" },
                      "annotations": { "readOnlyHint": false, "destructiveHint": true },
                      "policy": { "confirm": true }
                    }]
                  }
                },
                "video": { "input": { "camera": false } },
                "runtime_tools": { "end_call": true }
              },
              "expressiveness": 1.5
            }
            """, sent.Body);
        Assert.Equal("st_secret", response.Token);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 12, 1, 0, TimeSpan.Zero), response.ExpiresAt);
        Assert.Equal(["no end_user_id"], response.Warnings);
        Assert.Null(_httpClient.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public async Task EmptySessionTokenRequestSendsEmptyObject()
    {
        _handler.Respond(HttpStatusCode.Created, """{"token":"st_x","expires_at":"2026-12-10T12:01:00Z","warnings":[]}""");

        await _client.CreateSessionTokenAsync(new CreateSessionTokenRequest());

        Assert.Equal("{}", _handler.Requests[0].Body);
    }

    [Fact]
    public void DelegationFactoriesSerializeToDocumentedShapes()
    {
        Assert.Equal("""{"type":"client"}""", JsonSerializer.Serialize(Delegation.Client(), NuanceJson.Options));
        Assert.Equal("""{"type":"none"}""", JsonSerializer.Serialize(Delegation.None(), NuanceJson.Options));
        Assert.Equal(
            """{"type":"responses","responses":{"model":"default","tools":[]}}""",
            JsonSerializer.Serialize(Delegation.ForResponses(new ResponsesDelegation()), NuanceJson.Options));
    }

    [Fact]
    public void ResponsesDelegationSendsAdditionalProperties()
    {
        var delegation = new ResponsesDelegation
        {
            AdditionalProperties = new Dictionary<string, object?> { ["reasoning"] = "low" },
        };

        var json = JsonSerializer.Serialize(delegation, NuanceJson.Options);

        Assert.Equal("""{"model":"default","tools":[],"reasoning":"low"}""", json);
    }

    [Fact]
    public void SessionTokenResponseToStringHidesToken()
    {
        var response = new SessionTokenResponse { Token = "st_secret", ExpiresAt = DateTimeOffset.UnixEpoch };

        Assert.DoesNotContain("st_secret", response.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTranscriptReadsTurnsAndWords()
    {
        _handler.Respond(HttpStatusCode.OK, """
            {"turns":[{"role":"user","content":"Hi there","start":0.5,"end":1.25,
              "words":[{"text":"Hi","offset":0,"start":0.5,"end":0.7},{"text":"there","offset":3,"start":0.8,"end":1.25}]}]}
            """);

        var transcript = await _client.GetTranscriptAsync(ConversationId);

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal($"https://api.nuancelabs.ai/conversation/{ConversationId}/transcript", sent.Uri.ToString());
        Assert.Equal("Bearer " + ApiKey, sent.Authorization);
        Assert.Null(sent.Body);
        var turn = Assert.Single(transcript!.Turns);
        Assert.Equal("user", turn.Role);
        Assert.Equal("Hi there", turn.Content);
        Assert.Equal(1.25, turn.End);
        Assert.Equal(3, turn.Words[1].Offset);
        Assert.Equal("there", turn.Words[1].Text);
    }

    [Fact]
    public async Task GetTranscriptReturnsNullUntilReady()
    {
        _handler.Respond(HttpStatusCode.OK, "null");

        var transcript = await _client.GetTranscriptAsync(ConversationId);

        Assert.Null(transcript);
    }

    [Fact]
    public async Task ListActiveConversationsReadsItemsAndUnknownStatus()
    {
        _handler.Respond(HttpStatusCode.OK, $$"""
            {"items":[
              {"id":"{{ConversationId}}","status":"connected","created_at":"2026-12-10T12:00:00Z","started_at":"2026-12-10T12:00:20Z"},
              {"id":"{{Guid.Empty}}","status":"hibernating","created_at":"2026-12-10T12:05:00Z","started_at":null}
            ]}
            """);

        var active = await _client.ListActiveConversationsAsync();

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal("https://api.nuancelabs.ai/conversations/active", sent.Uri.ToString());
        Assert.Equal("Bearer " + ApiKey, sent.Authorization);
        Assert.Equal(2, active.Items.Count);
        Assert.Equal(ConversationId, active.Items[0].Id);
        Assert.Equal(ConversationStatus.Connected, active.Items[0].Status);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 12, 0, 20, TimeSpan.Zero), active.Items[0].StartedAt);
        Assert.Equal(ConversationStatus.Unknown, active.Items[1].Status);
        Assert.Null(active.Items[1].StartedAt);
    }

    [Fact]
    public async Task EndConversationPostsWithZeroContentLength()
    {
        _handler.Respond(HttpStatusCode.OK, $$"""
            {"id":"{{ConversationId}}","status":"ended","created_at":"2026-12-10T12:00:00Z","started_at":null}
            """);

        var state = await _client.EndConversationAsync(ConversationId);

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal($"https://api.nuancelabs.ai/conversation/{ConversationId}/end", sent.Uri.ToString());
        Assert.Equal("Bearer " + ApiKey, sent.Authorization);
        Assert.Equal(0, sent.ContentLength);
        Assert.Equal(string.Empty, sent.Body);
        Assert.Equal(ConversationStatus.Ended, state.Status);
        Assert.Equal(ConversationId, state.Id);
    }

    [Fact]
    public async Task GetUsageReadsLimitsAndCredits()
    {
        _handler.Respond(HttpStatusCode.OK, """
            {"limits":{"concurrent_sessions":2,"daily_credits":100,"api_keys":5,"hourly_conversations":30},
             "credits":{"used":40,"remaining":60,"renews_at":"2026-12-11T00:00:00Z"},
             "credit_balance":10,"available_credits":70,"active_sessions":1}
            """);

        var usage = await _client.GetUsageAsync();

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal("https://api.nuancelabs.ai/usage", sent.Uri.ToString());
        Assert.Equal("Bearer " + ApiKey, sent.Authorization);
        Assert.Equal(2, usage.Limits.ConcurrentSessions);
        Assert.Equal(100, usage.Limits.DailyCredits);
        Assert.Equal(5, usage.Limits.ApiKeys);
        Assert.Equal(30, usage.Limits.HourlyConversations);
        Assert.Equal(40, usage.Credits.Used);
        Assert.Equal(60, usage.Credits.Remaining);
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero), usage.Credits.RenewsAt);
        Assert.Equal(10, usage.CreditBalance);
        Assert.Equal(70, usage.AvailableCredits);
        Assert.Equal(1, usage.ActiveSessions);
    }

    [Theory]
    [InlineData("https://example.test/v1")]
    [InlineData("https://example.test/v1/")]
    public async Task BaseAddressWorksWithOrWithoutTrailingSlash(string baseAddress)
    {
        _handler.Respond(HttpStatusCode.OK, """{"items":[]}""");
        var client = new NuanceServerClient(_httpClient, ApiKey, new NuanceClientOptions { BaseAddress = new Uri(baseAddress) });

        await client.ListActiveConversationsAsync();

        Assert.Equal("https://example.test/v1/conversations/active", _handler.Requests[0].Uri.ToString());
    }

    [Theory]
    [InlineData("http://api.example.test/")]
    [InlineData("http://10.0.0.5/")]
    [InlineData("ws://localhost/")]
    [InlineData("ftp://api.example.test/")]
    public void NonHttpsBaseAddressOffLoopbackIsRejected(string baseAddress)
    {
        var options = new NuanceClientOptions { BaseAddress = new Uri(baseAddress) };

        Assert.Throws<ArgumentException>(() => new NuanceServerClient(_httpClient, ApiKey, options));
        Assert.Throws<ArgumentException>(() => new NuanceConversationClient(_httpClient, "st_test_token", options));
    }

    [Theory]
    [InlineData("http://localhost:5000/", "http://localhost:5000/conversations/active")]
    [InlineData("http://127.0.0.1:5000/", "http://127.0.0.1:5000/conversations/active")]
    [InlineData("http://[::1]:5000/", "http://[::1]:5000/conversations/active")]
    public async Task HttpBaseAddressOnLoopbackIsAllowed(string baseAddress, string expected)
    {
        _handler.Respond(HttpStatusCode.OK, """{"items":[]}""");
        var client = new NuanceServerClient(_httpClient, ApiKey, new NuanceClientOptions { BaseAddress = new Uri(baseAddress) });

        await client.ListActiveConversationsAsync();

        Assert.Equal(expected, _handler.Requests[0].Uri.ToString());
    }

    private static void AssertJsonEqual(string expected, string? actual)
    {
        Assert.NotNull(actual);
        var expectedNode = JsonNode.Parse(expected);
        var actualNode = JsonNode.Parse(actual);
        Assert.True(
            JsonNode.DeepEquals(expectedNode, actualNode),
            $"Expected {expectedNode?.ToJsonString()} but got {actualNode?.ToJsonString()}");
    }
}
