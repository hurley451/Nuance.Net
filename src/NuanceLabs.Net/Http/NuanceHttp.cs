using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using NuanceLabs.Net.Serialization;

namespace NuanceLabs.Net;

internal sealed class NuanceHttp
{
    private readonly HttpClient _httpClient;
    private readonly string _credential;
    private readonly Uri _baseAddress;

    public NuanceHttp(HttpClient httpClient, string credential, NuanceClientOptions? options)
    {
        _httpClient = httpClient;
        _credential = credential;
        _baseAddress = NormalizeBaseAddress((options ?? new NuanceClientOptions()).BaseAddress);
    }

    public static HttpContent JsonBody<T>(T value)
    {
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value, NuanceJson.Options));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    public static HttpContent EmptyBody()
    {
        var content = new ByteArrayContent([]);
        content.Headers.ContentLength = 0;
        return content;
    }

    public async Task<T> SendAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
        where T : class
    {
        return await SendAllowingNullAsync<T>(method, path, content, cancellationToken).ConfigureAwait(false)
            ?? throw new JsonException($"The Nuance API answered null for {method} /{path}.");
    }

    public async Task<T?> SendAllowingNullAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
        where T : class
    {
        using var request = new HttpRequestMessage(method, new Uri(_baseAddress, path));
        request.Content = content;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _credential);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw NuanceApiException.FromResponse(response, body);
        }

        return JsonSerializer.Deserialize<T>(body, NuanceJson.Options);
    }

    private static Uri NormalizeBaseAddress(Uri baseAddress)
    {
        if (baseAddress is null || !baseAddress.IsAbsoluteUri)
        {
            throw new ArgumentException("The base address must be an absolute URI.", nameof(baseAddress));
        }

        var secure = baseAddress.Scheme == Uri.UriSchemeHttps;
        var loopbackHttp = baseAddress.Scheme == Uri.UriSchemeHttp && IsLoopback(baseAddress);
        if (!secure && !loopbackHttp)
        {
            throw new ArgumentException(
                "The base address must use https, or http only on a loopback host (localhost, 127.0.0.1, ::1).",
                nameof(baseAddress));
        }

        var text = baseAddress.AbsoluteUri;
        return text.EndsWith('/') ? baseAddress : new Uri(text + "/");
    }

    private static bool IsLoopback(Uri address) =>
        string.Equals(address.Host, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(address.DnsSafeHost, out var ip) && IPAddress.IsLoopback(ip));
}
