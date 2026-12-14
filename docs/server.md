# Server routes

`NuanceServerClient` calls the routes that take your organization's API key (`nk_…`). Use it on your server only:
the key must never reach a browser or an app.

```csharp
using NuanceLabs.Net;

using var http = new HttpClient();
var server = new NuanceServerClient(http, Environment.GetEnvironmentVariable("NUANCE_API_KEY")!);
```

The client does not own the `HttpClient`; reuse one, or one from `IHttpClientFactory`, for the life of your app.

## Minting a session token

A session token (`st_…`) starts one conversation. What you put in the request is fixed for that conversation: the
persona, its prompt, the tools and your id for the person.

```csharp
using NuanceLabs.Net;
using NuanceLabs.Net.Tools;
using System.Text.Json.Nodes;

var token = await server.CreateSessionTokenAsync(new CreateSessionTokenRequest
{
    Personality = new PersonalityChoice { PersonaId = Personas.Sam, SystemPrompt = "You are Sam. You help the user track orders." },
    EndUserId = "user-123",
    InterfaceSetup = new InterfaceSetup
    {
        Delegation = Delegation.ForResponses(new ResponsesDelegation
        {
            Tools =
            [
                new NuanceTool
                {
                    Name = "find_order",
                    Description = "Looks up an order by its number.",
                    Parameters = JsonNode.Parse("""
                        {"type":"object","properties":{"number":{"type":"string"}},"required":["number"]}
                        """)!.AsObject(),
                    Annotations = new ToolAnnotations { ReadOnlyHint = true },
                },
            ],
        }),
    },
});

foreach (var warning in token.Warnings)
{
    Console.WriteLine(warning);
}
```

- `Personas` holds the persona ids the API accepts: `Sam`, `Sonia` and `Mira`.
- Give the persona a name in `SystemPrompt`; it has none otherwise.
- Send `EndUserId` with every token, so policy pauses apply to that person only. Use your own opaque id, never an
  email address or a name.
- `Warnings` lists what the API suggests you change, such as a tool it could not use. Log them.

## Other routes

| Method | Route |
| --- | --- |
| `GetTranscriptAsync(conversationId)` | `GET /conversation/{id}/transcript`; `null` until the transcript is ready, shortly after the conversation ends. |
| `ListActiveConversationsAsync()` | `GET /conversations/active`: running and starting conversations, oldest first. |
| `EndConversationAsync(conversationId)` | `POST /conversation/{id}/end`: ends a conversation as if the person hung up. |
| `GetUsageAsync()` | `GET /usage`: limits, today's credits, credit balance and active conversations. |

Check `GetUsageAsync` before starting a conversation to avoid a `409` (too many at once) or `429` (no credits left).

## Errors

Every route throws `NuanceApiException` when the API answers with an error status:

| Property | Meaning |
| --- | --- |
| `StatusCode` | The HTTP status. |
| `Code` | The API's error code, such as `credits_spent` or `start_limit`. |
| `Detail` | The API's explanation. |
| `ErrorType` | The error's type, when the API sends one. |
| `RetryAfter` | How long to wait before retrying, from the response. |
| `RenewsAt` | When credits renew, for `credits_spent`. |
| `RequestId` | The request id to quote to Nuance Labs support. |
| `Body` | The whole error body as JSON. |

## Base address

`NuanceClientOptions.BaseAddress` defaults to `https://api.nuancelabs.ai/`. It must use https; plain http is
accepted only on a loopback host (`localhost`, `127.0.0.1`, `::1`), for a local test server.

```csharp
var server = new NuanceServerClient(http, apiKey, new NuanceClientOptions { BaseAddress = new Uri("http://127.0.0.1:8080/") });
```
