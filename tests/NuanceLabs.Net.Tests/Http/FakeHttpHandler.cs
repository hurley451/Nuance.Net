using System.Net;
using System.Text;

namespace NuanceLabs.Net.Tests.Http;

internal sealed record RecordedRequest(
    HttpMethod Method,
    Uri Uri,
    string? Authorization,
    string? Body,
    long? ContentLength,
    string? ContentType);

internal sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Queue<Func<CancellationToken, Task<HttpResponseMessage>>> _responses = new();

    public List<RecordedRequest> Requests { get; } = [];

    public static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public FakeHttpHandler Respond(HttpStatusCode status, string body)
    {
        _responses.Enqueue(_ => Task.FromResult(Json(status, body)));
        return this;
    }

    public FakeHttpHandler Respond(Func<HttpResponseMessage> response)
    {
        _responses.Enqueue(_ => Task.FromResult(response()));
        return this;
    }

    public FakeHttpHandler Respond(Func<CancellationToken, Task<HttpResponseMessage>> response)
    {
        _responses.Enqueue(response);
        return this;
    }

    public FakeHttpHandler Fail(int times = 1)
    {
        for (var i = 0; i < times; i++)
        {
            _responses.Enqueue(_ => throw new HttpRequestException("Connection refused."));
        }

        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(
            request.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            body,
            request.Content?.Headers.ContentLength,
            request.Content?.Headers.ContentType?.MediaType));

        if (!_responses.TryDequeue(out var next))
        {
            throw new InvalidOperationException("No response queued.");
        }

        return await next(cancellationToken);
    }
}
