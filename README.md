# Nuance.Net

Unofficial .NET SDK for the [Nuance Labs](https://docs.nuancelabs.ai/) Live API.

| Package | What it holds |
| --- | --- |
| `Nuance.Net` | The HTTP routes, the Live event protocol, tool definitions and results. No media or LiveKit dependency. |
| `Nuance.Net.LiveKit` | An `IRoomConnector` over [Livekit.Rtc.Dotnet](https://www.nuget.org/packages/Livekit.Rtc.Dotnet) that joins the conversation room's data channel. |

Targets .NET 10. The API is in preview and so is this SDK: names and shapes may change between versions.

## Server routes (API key)

Keep the `nk_…` API key on your server. Mint a session token there and hand only the token to the page or app.

```csharp
using Nuance.Net;
using Nuance.Net.Tools;
using System.Text.Json.Nodes;

using var http = new HttpClient();
var server = new NuanceServerClient(http, Environment.GetEnvironmentVariable("NUANCE_API_KEY")!);

var token = await server.CreateSessionTokenAsync(new CreateSessionTokenRequest
{
    Personality = new PersonalityChoice { PersonaId = Personas.Sam, SystemPrompt = "You help the user track orders." },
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

`NuanceServerClient` also reads transcripts, lists active conversations, ends a conversation and reads usage.
Errors throw `NuanceApiException` with the status, `code`, `detail`, retry delay and request id.

## Running a conversation (session token)

`NuanceLiveConversation` creates the conversation, polls its events (which keeps it alive), joins the room when it
is admitted, and returns when it ends. Cancelling before the room is joined abandons the conversation; cancelling
after hangs up and leaves the room.

```csharp
using Nuance.Net;
using Nuance.Net.LiveKit;
using Nuance.Net.Realtime;
using System.Text.Json.Nodes;

using var http = new HttpClient();
var client = new NuanceConversationClient(http, sessionToken);
var conversation = new NuanceLiveConversation(client, new LiveKitRoomConnector());

conversation.RouteEventReceived += (_, e) => Console.WriteLine($"conversation: {e.Type}");
conversation.SessionReady = (session, _) =>
{
    session.EventReceived += (_, e) => Console.WriteLine($"live: {e.Type}");
    session.ToolHandler = (call, ct) => Task.FromResult(call.Name switch
    {
        "find_order" when call.Arguments?["number"]?.GetValue<string>() is { } number
            => ToolOutput.Json(new JsonObject { ["number"] = number, ["status"] = "shipped" }),
        _ => ToolOutput.Error("I can't do that."),
    });
    return Task.CompletedTask;
};

var ended = await conversation.RunAsync(cancellationToken);
Console.WriteLine($"ended: {ended?.Reason}");
```

`NuanceConversationClient` exposes the routes one by one as well: create, read, poll events (`GetEventsAsync`,
`FollowAsync`) and abandon.

## The Live session

`NuanceLiveSession` speaks the event protocol over any `IRoomTransport`:

- answers clock-sync pings and joins `message.part` series into whole events;
- raises every event as a typed `LiveEvent` (`SessionStartedEvent`, `ResponseEvent`, `SessionClosedEvent`, …),
  keeping the raw JSON;
- tracks tool requests and turns each function call into a `ToolCall`, answered through `ToolHandler` or
  `SendToolResultAsync`; the results of one request are sent together, followed by `response.create`;
- sends events, as one packet when they fit and as a text stream when they do not: `CreateResponseAsync`,
  `AppendAsync`, `SendUserMessageAsync`, `InterruptAsync`, `HoldFloorAsync`, `MuteUserAsync`, `SetToolsAsync`,
  `CloseAsync`.

`ToolOutput` checks the documented limits before anything is sent: 24,000 characters of text and at most four
images per result.

Implement `IRoomConnector` and `IRoomTransport` to use another LiveKit client.

## Building

```bash
dotnet build Nuance.Net.slnx
```

```bash
dotnet test Nuance.Net.slnx
```

## License

MIT
