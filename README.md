![NuanceLabs.Net icon](https://raw.githubusercontent.com/hurley451/NuanceLabs.Net/main/assets/icon.png)

# NuanceLabs.Net

[![CI](https://github.com/hurley451/NuanceLabs.Net/actions/workflows/ci.yml/badge.svg)](https://github.com/hurley451/NuanceLabs.Net/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/vpre/NuanceLabs.Net?label=NuanceLabs.Net)](https://www.nuget.org/packages/NuanceLabs.Net)
[![NuGet](https://img.shields.io/nuget/vpre/NuanceLabs.Net.LiveKit?label=NuanceLabs.Net.LiveKit)](https://www.nuget.org/packages/NuanceLabs.Net.LiveKit)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/hurley451/NuanceLabs.Net/blob/main/LICENSE)

A .NET client for the [Nuance Labs](https://docs.nuancelabs.ai/) Live API. Mint session tokens on your server, run a
Nuance Live conversation from a .NET app, and answer the persona's tool calls in C#.

> **Unofficial and independent.** NuanceLabs.Net is a community project. It is not affiliated with, endorsed by,
> sponsored by or supported by Nuance Labs, Inc., and it is unrelated to Nuance Communications, Inc. For support with
> the Live API itself, contact Nuance Labs. The Live API is in preview, and so is this SDK: names and shapes may change
> before 1.0.

## Packages

| Package | Contents |
| --- | --- |
| [`NuanceLabs.Net`](https://www.nuget.org/packages/NuanceLabs.Net) | HTTP clients for every API route, the Live event protocol, tool definitions and tool results. No dependencies outside .NET. |
| [`NuanceLabs.Net.LiveKit`](https://www.nuget.org/packages/NuanceLabs.Net.LiveKit) | Joins the conversation's LiveKit room with [Livekit.Rtc.Dotnet](https://www.nuget.org/packages/Livekit.Rtc.Dotnet). |

## Install

```bash
dotnet add package NuanceLabs.Net --prerelease
dotnet add package NuanceLabs.Net.LiveKit --prerelease
```

Requires .NET 10. A server that only mints tokens or reads transcripts needs `NuanceLabs.Net` alone; add
`NuanceLabs.Net.LiveKit` to run conversations from .NET.

## Quickstart

Mint a session token on your server with your API key (`nk_…`), and hand only the token to the page or app that runs
the conversation:

```csharp
using NuanceLabs.Net;

using var http = new HttpClient();
var server = new NuanceServerClient(http, Environment.GetEnvironmentVariable("NUANCE_API_KEY")!);

var token = await server.CreateSessionTokenAsync(new CreateSessionTokenRequest
{
    Personality = new PersonalityChoice
    {
        PersonaId = Personas.Sam,
        SystemPrompt = "You are Sam. You help the user track orders.",
    },
    EndUserId = "user-123",
});

Console.WriteLine($"Token expires at {token.ExpiresAt:O}");
```

Run the conversation from .NET with that token, and answer the persona's tool calls:

```csharp
using NuanceLabs.Net;
using NuanceLabs.Net.LiveKit;
using NuanceLabs.Net.Realtime;

using var http = new HttpClient();
var conversation = new NuanceLiveConversation(
    new NuanceConversationClient(http, sessionToken),
    new LiveKitRoomConnector());

conversation.SessionReady = (session, transport, ct) =>
{
    session.ToolHandler = (call, ct) => Task.FromResult(ToolOutput.Error($"{call.Name} is not available."));
    return Task.CompletedTask;
};

var ended = await conversation.RunAsync();
Console.WriteLine($"Conversation ended: {ended?.Reason}");
```

The persona starts only once it hears a microphone track in the room; see
[publishing a microphone](https://github.com/hurley451/NuanceLabs.Net/blob/main/docs/conversations.md#the-microphone).

## Features

- Every documented route: session tokens, conversations, the events feed, abandon and end, transcripts, active
  conversations and usage.
- Errors as `NuanceApiException`, with the status, error code, detail, retry delay and request id.
- A conversation runner that creates the conversation, keeps its events feed open, joins the room once it is admitted
  and returns when it ends.
- The Live event protocol over any room transport: clock sync, `message.part` reassembly, typed events, and large
  events sent as text streams.
- Tool calls grouped by request and answered through one handler, with the documented result limits checked before
  anything is sent.

## Documentation

- [Server routes](https://github.com/hurley451/NuanceLabs.Net/blob/main/docs/server.md): tokens, transcripts, usage,
  ending conversations, errors.
- [Running a conversation](https://github.com/hurley451/NuanceLabs.Net/blob/main/docs/conversations.md): the runner,
  cancellation, publishing a microphone, single routes.
- [The Live session](https://github.com/hurley451/NuanceLabs.Net/blob/main/docs/live-session.md): events, tool calls,
  sending events, custom transports.
- [Nuance Labs API documentation](https://docs.nuancelabs.ai/)

## Building from source

```bash
git clone https://github.com/hurley451/NuanceLabs.Net.git
cd NuanceLabs.Net
dotnet test NuanceLabs.Net.slnx
```

The tests run offline; none of them call the live service.

## Contributing

Issues and pull requests are welcome; see [CONTRIBUTING.md](https://github.com/hurley451/NuanceLabs.Net/blob/main/CONTRIBUTING.md).
Report security problems as described in [SECURITY.md](https://github.com/hurley451/NuanceLabs.Net/blob/main/SECURITY.md).
Changes are listed in [CHANGELOG.md](https://github.com/hurley451/NuanceLabs.Net/blob/main/CHANGELOG.md).

## License

[MIT](https://github.com/hurley451/NuanceLabs.Net/blob/main/LICENSE)

## Trademarks

Nuance Labs, Nuance Live, and the related names and logos are trademarks of Nuance Labs, Inc. Nuance Communications is
a trademark of its owner, and other names are the property of their respective owners. They appear here only to
identify the API this library works with. Their use does not imply any affiliation with, or endorsement by, their
owners. The NuanceLabs.Net icon and artwork were made for this project and are not Nuance Labs logos.
