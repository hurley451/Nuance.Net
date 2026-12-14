using System.Net;

namespace NuanceLabs.Net.Tests.Http;

public sealed class ConversationFollowTests : IDisposable
{
    private static readonly Guid ConversationId = Guid.Parse("6f1c2a5e-0b7d-4c8e-9a3f-2d4b6e8f0a1c");

    private static readonly ConversationFollowOptions FastOptions = new()
    {
        RetryDelay = TimeSpan.FromMilliseconds(1),
        PollTimeout = TimeSpan.FromSeconds(5),
    };

    private readonly FakeHttpHandler _handler = new();
    private readonly HttpClient _httpClient;
    private readonly NuanceConversationClient _client;

    public ConversationFollowTests()
    {
        _httpClient = new HttpClient(_handler);
        _client = new NuanceConversationClient(_httpClient, "st_test_token");
    }

    public void Dispose() => _httpClient.Dispose();

    private static string Events(params string[] events) => "{\"events\":[" + string.Join(',', events) + "]}";

    private static string Ended(long id) => $$"""{"type":"ended","id":{{id}},"reason":"close_requested"}""";

    private static string Admitted(long id) => $$"""{"type":"admitted","id":{{id}},"livekit_url":"wss://room.example.test","token":"lk"}""";

    private async Task<List<ConversationRouteEvent>> FollowAll(
        long after = 0, ConversationFollowOptions? options = null, CancellationToken ct = default)
    {
        var events = new List<ConversationRouteEvent>();
        await foreach (var routeEvent in _client.FollowAsync(ConversationId, after, options ?? FastOptions, ct))
        {
            events.Add(routeEvent);
        }

        return events;
    }

    private List<string> AfterValues() =>
        _handler.Requests.Select(r => r.Uri.Query).ToList();

    [Fact]
    public async Task AdvancesAfterPastEveryEventIncludingUnknownAndStopsAtEnded()
    {
        _handler
            .Respond(HttpStatusCode.OK, Events("""{"type":"preparing","id":10}""", """{"type":"mystery","id":20}"""))
            .Respond(HttpStatusCode.OK, Events())
            .Respond(HttpStatusCode.OK, Events(Admitted(30)))
            .Respond(HttpStatusCode.OK, Events("""{"type":"started","id":40,"seconds_remaining":300}""", Ended(50)));

        var events = await FollowAll(after: 5);

        Assert.Equal(["?after=5", "?after=20", "?after=20", "?after=30"], AfterValues());
        Assert.Equal(["preparing", "mystery", "admitted", "started", "ended"], events.Select(e => e.Type));
        Assert.All(_handler.Requests, r => Assert.Equal("Bearer st_test_token", r.Authorization));
        Assert.All(_handler.Requests, r => Assert.Equal(HttpMethod.Get, r.Method));
        Assert.Equal($"/conversation/{ConversationId}/events", _handler.Requests[0].Uri.AbsolutePath);
    }

    [Fact]
    public async Task YieldsOldestFirstAndNothingAfterEnded()
    {
        _handler.Respond(HttpStatusCode.OK, Events(Ended(3), """{"type":"preparing","id":1}""", Admitted(2)));

        var events = await FollowAll();

        Assert.Equal([1L, 2L, 3L], events.Select(e => e.Id));
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task RetriesServerErrorsAndConnectionFailuresWithSameAfter()
    {
        _handler
            .Respond(HttpStatusCode.OK, Events("""{"type":"preparing","id":7}"""))
            .Respond(HttpStatusCode.ServiceUnavailable, """{"detail":"Busy.","code":"busy"}""")
            .Fail()
            .Respond(HttpStatusCode.OK, Events(Ended(8)));

        var events = await FollowAll();

        Assert.Equal(["?after=0", "?after=7", "?after=7", "?after=7"], AfterValues());
        Assert.IsType<EndedEvent>(events[^1]);
    }

    [Fact]
    public async Task RetriesPollsThatTimeOut()
    {
        var options = new ConversationFollowOptions
        {
            RetryDelay = TimeSpan.FromMilliseconds(1),
            PollTimeout = TimeSpan.FromMilliseconds(50),
        };
        _handler
            .Respond(async ct =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                throw new InvalidOperationException("Unreachable.");
            })
            .Respond(HttpStatusCode.OK, Events(Ended(1)));

        var events = await FollowAll(options: options);

        Assert.Equal(2, _handler.Requests.Count);
        Assert.IsType<EndedEvent>(Assert.Single(events));
    }

    [Fact]
    public async Task ThrowsAfterSixConsecutiveFailuresBeforeAdmitted()
    {
        _handler.Fail(times: 6).Respond(HttpStatusCode.OK, Events(Ended(1)));

        await Assert.ThrowsAsync<HttpRequestException>(() => FollowAll());

        Assert.Equal(6, _handler.Requests.Count);
    }

    public static TheoryData<ConversationFollowOptions> InvalidOptions => new()
    {
        new ConversationFollowOptions { RetryDelay = TimeSpan.FromMilliseconds(-1) },
        new ConversationFollowOptions { PollTimeout = TimeSpan.Zero },
        new ConversationFollowOptions { PollTimeout = TimeSpan.FromSeconds(-1) },
        new ConversationFollowOptions { MaxConsecutiveFailuresBeforeAdmitted = 0 },
    };

    [Theory]
    [MemberData(nameof(InvalidOptions))]
    public async Task InvalidOptionsThrowBeforeAnyPoll(ConversationFollowOptions options)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => FollowAll(options: options));

        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task ZeroRetryDelayAndOneAllowedFailureAreValid()
    {
        _handler.Fail(times: 1).Respond(HttpStatusCode.OK, Events(Ended(1)));
        var options = new ConversationFollowOptions { RetryDelay = TimeSpan.Zero, MaxConsecutiveFailuresBeforeAdmitted = 1 };

        await Assert.ThrowsAsync<HttpRequestException>(() => FollowAll(options: options));

        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task SuccessResetsTheFailureCount()
    {
        _handler
            .Fail(times: 5)
            .Respond(HttpStatusCode.OK, Events())
            .Fail(times: 5)
            .Respond(HttpStatusCode.OK, Events(Ended(1)));

        var events = await FollowAll();

        Assert.Single(events);
        Assert.Equal(12, _handler.Requests.Count);
    }

    [Fact]
    public async Task KeepsRetryingAfterAdmitted()
    {
        _handler
            .Respond(HttpStatusCode.OK, Events(Admitted(1)))
            .Fail(times: 4)
            .Respond(HttpStatusCode.ServiceUnavailable, """{"detail":"Busy.","code":"busy"}""")
            .Respond(HttpStatusCode.InternalServerError, "oops")
            .Fail(times: 2)
            .Respond(HttpStatusCode.OK, Events(Ended(2)));

        var events = await FollowAll();

        Assert.Equal([1L, 2L], events.Select(e => e.Id));
        Assert.Equal(10, _handler.Requests.Count);
        Assert.All(AfterValues().Skip(1), query => Assert.Equal("?after=1", query));
    }

    [Fact]
    public async Task ClientErrorThrowsAtOnce()
    {
        _handler
            .Respond(HttpStatusCode.Unauthorized, """{"detail":"Not authenticated.","code":"not_authenticated"}""")
            .Respond(HttpStatusCode.OK, Events(Ended(1)));

        var exception = await Assert.ThrowsAsync<NuanceApiException>(() => FollowAll());

        Assert.Equal(401, exception.StatusCode);
        Assert.Equal("not_authenticated", exception.Code);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task CancellationStopsAPendingPoll()
    {
        using var cancellation = new CancellationTokenSource();
        _handler.Respond(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("Unreachable.");
        });

        var follow = FollowAll(ct: cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => follow);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task CancellationStopsTheRetryWait()
    {
        using var cancellation = new CancellationTokenSource();
        var options = new ConversationFollowOptions { RetryDelay = TimeSpan.FromMinutes(5) };
        _handler.Respond(_ =>
        {
            cancellation.CancelAfter(TimeSpan.FromMilliseconds(20));
            throw new HttpRequestException("Connection refused.");
        });

        var follow = FollowAll(options: options, ct: cancellation.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => follow).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(_handler.Requests);
    }
}
