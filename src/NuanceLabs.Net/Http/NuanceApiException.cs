using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NuanceLabs.Net;

/// <summary>
/// The Nuance API answered with an error status.
/// </summary>
public sealed class NuanceApiException : Exception
{
    /// <summary>Creates an exception with no API answer.</summary>
    public NuanceApiException()
    {
    }

    /// <summary>Creates an exception with no API answer.</summary>
    /// <param name="message">The error message.</param>
    public NuanceApiException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with no API answer.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The cause.</param>
    public NuanceApiException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    private NuanceApiException(
        int statusCode,
        string? code,
        string? detail,
        string? errorType,
        TimeSpan? retryAfter,
        DateTimeOffset? renewsAt,
        string? requestId,
        JsonNode? body)
        : base(FormatMessage(statusCode, code, detail))
    {
        StatusCode = statusCode;
        Code = code;
        Detail = detail;
        ErrorType = errorType;
        RetryAfter = retryAfter;
        RenewsAt = renewsAt;
        RequestId = requestId;
        Body = body;
    }

    /// <summary>The HTTP status code.</summary>
    public int StatusCode { get; }

    /// <summary>The error's <c>code</c>, or <c>error.code</c> when there is no top-level one.</summary>
    public string? Code { get; }

    /// <summary>The <c>detail</c> message when it is a string; on a 422 it is a list, kept in <see cref="Body"/>.</summary>
    public string? Detail { get; }

    /// <summary>The safety refusal's <c>error.type</c>, such as <c>policy_error</c>.</summary>
    public string? ErrorType { get; }

    /// <summary>When to try again, from <c>retry_after_seconds</c> or the <c>Retry-After</c> header.</summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>When credits renew, from <c>renews_at</c>.</summary>
    public DateTimeOffset? RenewsAt { get; }

    /// <summary>The id to quote to Nuance support, from <c>request_id</c> or the <c>request-id</c> header.</summary>
    public string? RequestId { get; }

    /// <summary>The whole error body, when it was JSON.</summary>
    public JsonNode? Body { get; }

    internal static NuanceApiException FromResponse(HttpResponseMessage response, string content)
    {
        var body = TryParse(content);
        var json = body as JsonObject;
        var error = json?["error"] as JsonObject;

        var code = ReadString(json, "code") ?? ReadString(error, "code");
        var detail = ReadString(json, "detail");
        var errorType = ReadString(error, "type");
        var retryAfter = ReadSeconds(json, "retry_after_seconds")
            ?? ReadSeconds(error, "retry_after_seconds")
            ?? ReadRetryAfterHeader(response.Headers.RetryAfter);
        var renewsAt = ReadString(json, "renews_at") is { } renews
            && DateTimeOffset.TryParse(renews, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed
                : (DateTimeOffset?)null;
        var requestId = ReadString(json, "request_id")
            ?? (response.Headers.TryGetValues("request-id", out var values) ? values.FirstOrDefault() : null);

        return new NuanceApiException(
            (int)response.StatusCode, code, detail, errorType, retryAfter, renewsAt, requestId, body);
    }

    private static string FormatMessage(int statusCode, string? code, string? detail)
    {
        var message = new StringBuilder("Nuance API answered ").Append(statusCode.ToString(CultureInfo.InvariantCulture));
        if (code is not null)
        {
            message.Append(' ').Append(code);
        }

        if (detail is not null)
        {
            message.Append(": ").Append(detail);
        }

        return message.ToString();
    }

    private static JsonNode? TryParse(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(content);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadString(JsonObject? json, string name) =>
        json?[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static TimeSpan? ReadSeconds(JsonObject? json, string name) =>
        json?[name] is JsonValue value && value.TryGetValue<double>(out var seconds) ? TimeSpan.FromSeconds(seconds) : null;

    private static TimeSpan? ReadRetryAfterHeader(RetryConditionHeaderValue? header)
    {
        if (header?.Delta is { } delta)
        {
            return delta;
        }

        if (header?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }

        return null;
    }
}
