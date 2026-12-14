using System.Net;
using System.Text.Json.Nodes;

namespace NuanceLabs.Net.Tests.Http;

public sealed class NuanceApiExceptionTests : IDisposable
{
    private const string ApiKey = "nk_test_key";

    private readonly FakeHttpHandler _handler = new();
    private readonly HttpClient _httpClient;
    private readonly NuanceServerClient _client;

    public NuanceApiExceptionTests()
    {
        _httpClient = new HttpClient(_handler);
        _client = new NuanceServerClient(_httpClient, ApiKey);
    }

    public void Dispose() => _httpClient.Dispose();

    [Fact]
    public async Task PlainErrorCarriesCodeAndDetail()
    {
        _handler.Respond((HttpStatusCode)409, """{"detail":"Too many conversations.","code":"concurrency_limit","active":2,"limit":2}""");

        var exception = await Assert.ThrowsAsync<NuanceApiException>(() => _client.GetUsageAsync());

        Assert.Equal(409, exception.StatusCode);
        Assert.Equal("concurrency_limit", exception.Code);
        Assert.Equal("Too many conversations.", exception.Detail);
        Assert.Null(exception.ErrorType);
        Assert.Null(exception.RetryAfter);
        Assert.Equal(2, exception.Body!["active"]!.GetValue<int>());
        Assert.Equal("Nuance API answered 409 concurrency_limit: Too many conversations.", exception.Message);
        Assert.DoesNotContain(ApiKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidationErrorKeepsDetailListInBody()
    {
        _handler.Respond((HttpStatusCode)422, """
            {"detail":[{"loc":["body","end_user_id"],"msg":"String should match pattern","type":"string_pattern_mismatch"}]}
            """);

        var exception = await Assert.ThrowsAsync<NuanceApiException>(() => _client.GetUsageAsync());

        Assert.Equal(422, exception.StatusCode);
        Assert.Null(exception.Code);
        Assert.Null(exception.Detail);
        var detail = Assert.IsType<JsonArray>(exception.Body!["detail"], exactMatch: false);
        Assert.Single(detail);
        Assert.Equal("Nuance API answered 422", exception.Message);
    }

    [Fact]
    public async Task SafetyRefusalReadsNestedErrorCode()
    {
        _handler.Respond(HttpStatusCode.BadRequest, """
            {"detail":"The review refused the prompt.","type":"error",
             "error":{"type":"policy_error","code":"app_review_refused","message":"The review refused the prompt."},
             "request_id":"req_01JC3M5Z8Q4T6V2X9B7N1K0F3D"}
            """);

        var exception = await Assert.ThrowsAsync<NuanceApiException>(
            () => _client.CreateSessionTokenAsync(new CreateSessionTokenRequest()));

        Assert.Equal(400, exception.StatusCode);
        Assert.Equal("app_review_refused", exception.Code);
        Assert.Equal("policy_error", exception.ErrorType);
        Assert.Equal("req_01JC3M5Z8Q4T6V2X9B7N1K0F3D", exception.RequestId);
        Assert.Equal("Nuance API answered 400 app_review_refused: The review refused the prompt.", exception.Message);
    }

    [Fact]
    public async Task RetryAfterAndRequestIdFallBackToHeaders()
    {
        _handler.Respond(() =>
        {
            var response = FakeHttpHandler.Json(HttpStatusCode.ServiceUnavailable, """{"detail":"Busy.","code":"busy"}""");
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
            response.Headers.Add("request-id", "req_header");
            return response;
        });

        var exception = await Assert.ThrowsAsync<NuanceApiException>(() => _client.GetUsageAsync());

        Assert.Equal(TimeSpan.FromSeconds(7), exception.RetryAfter);
        Assert.Equal("req_header", exception.RequestId);
    }

    [Fact]
    public async Task BodyRetryAfterAndRenewsAtWin()
    {
        _handler.Respond(() =>
        {
            var response = FakeHttpHandler.Json(
                HttpStatusCode.TooManyRequests,
                """{"detail":"Out of credits.","code":"credits_spent","retry_after_seconds":3,"renews_at":"2026-12-11T00:00:00Z"}""");
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(99));
            return response;
        });

        var exception = await Assert.ThrowsAsync<NuanceApiException>(() => _client.GetUsageAsync());

        Assert.Equal(TimeSpan.FromSeconds(3), exception.RetryAfter);
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero), exception.RenewsAt);
    }

    [Fact]
    public async Task NestedRetryAfterIsReadWhenTheTopLevelOneIsMissing()
    {
        _handler.Respond((HttpStatusCode)429, """
            {"type":"error","error":{"type":"rate_limit_error","code":"rate_limited","message":"Slow down.","retry_after_seconds":12}}
            """);

        var exception = await Assert.ThrowsAsync<NuanceApiException>(() => _client.GetUsageAsync());

        Assert.Equal("rate_limited", exception.Code);
        Assert.Equal(TimeSpan.FromSeconds(12), exception.RetryAfter);
    }

    [Fact]
    public async Task NonJsonErrorBodyStillThrows()
    {
        _handler.Respond(() => new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent("<html>Bad gateway</html>"),
        });

        var exception = await Assert.ThrowsAsync<NuanceApiException>(() => _client.GetUsageAsync());

        Assert.Equal(502, exception.StatusCode);
        Assert.Null(exception.Body);
        Assert.Null(exception.Code);
        Assert.Equal("Nuance API answered 502", exception.Message);
    }
}
