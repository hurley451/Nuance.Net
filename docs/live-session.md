# The Live session

`NuanceLiveSession` speaks the Nuance Live event protocol over any `IRoomTransport`. `NuanceLiveConversation` creates
one for you; create it yourself when you join the room another way.

## What it handles

- Answers clock-sync pings.
- Joins `message.part` series into whole events, and drops series with a mismatched id or over the size limits.
- Raises every event as a typed `LiveEvent`, keeping the raw JSON: `SessionStartedEvent`, `ResponseEvent`,
  `InputTranscriptDeltaEvent`, `InputTranscriptDoneEvent`, `OutputTranscriptDeltaEvent`, `OutputAudioDoneEvent`,
  `DelegationCreatedEvent`, `InfoEvent`, `ErrorEvent`, `SessionClosedEvent`. Events it does not know are raised as
  `LiveEvent`.
- Sends events as one packet when they fit and as a text stream when they do not.

## Tool calls

Each function call the persona makes arrives as a `ToolCall` with its `Name`, `CallId`, `DelegationId`, the raw
`ArgumentsJson` and the parsed `Arguments`. Answer through `ToolHandler`:

```csharp
session.ToolHandler = (call, ct) => Task.FromResult(call.Name switch
{
    "find_order" when call.Arguments?["number"]?.GetValue<string>() is { } number
        => ToolOutput.Json(new JsonObject { ["number"] = number, ["status"] = "shipped" }),
    _ => ToolOutput.Error("I can't do that."),
});
```

or, without a handler, listen to `ToolCallReceived` and answer each call with `SendToolResultAsync`. The results of
one request are sent together, followed by `response.create`, so the persona answers once.

`ToolRequestFailed` is raised when Nuance reports a tool request failed; that request's results are dropped.
`BackgroundError` is raised for failures with no caller to throw to, such as a failed clock-sync reply or an
exception from a handler, and may be raised from any thread.

`ToolOutput` builds results: `Text`, `Json`, `Error`, and `Parts` for text mixed with images
(`ToolOutputPart.Text`, `ToolOutputPart.Image` with a data URL). The documented limits are checked before anything is
sent: 24,000 characters of text and at most four images per result.

## Sending events

| Method | Sends |
| --- | --- |
| `CreateResponseAsync(instructions)` | `response.create`: asks the persona to speak, optionally with instructions. |
| `AppendAsync(...)` | Gives the persona a line without asking it to answer: thinking, instructions or commentary. |
| `SendUserMessageAsync(text)` | Words the person typed, for the persona to answer. Needs tools on (`responses` delegation). |
| `InterruptAsync()` | Stops the persona's reply at once. |
| `HoldFloorAsync(...)`, `ReleaseFloorAsync()` | Keeps the persona from speaking up on its own, and ends that hold. |
| `MuteUserAsync()`, `UnmuteUserAsync()` | Makes the persona hear the microphone as silence, and hear it again. |
| `SetToolsAsync(tools)` | Replaces the tools the persona may call. Pass every tool that can run now, each as the session token listed it. |
| `CloseAsync()` | Hangs up. Before `session.started` it sends nothing. |
| `SendAsync(json)` | Any other event. |

## Starting

A session starts reading as soon as it is created. Create it with `AutoStart = false` in `NuanceLiveSessionOptions`
to set its handlers before any event is raised, then call `Start()`.

## Custom transports

`NuanceLabs.Net` has no LiveKit dependency. To use another LiveKit client, implement these interfaces from the
`NuanceLabs.Net.Realtime.Transport` namespace:

- `IRoomConnector`: joins the room from a `RoomJoinInfo` (the LiveKit URL and participant token) and returns a
  transport.
- `IRoomTransport`: raises `DataReceived` for packets on the room's topics (`NuanceLiveTopics`), publishes packets
  and text streams (`PublishDataAsync`, `SendTextStreamAsync`), and raises `Disconnected`.

A transport should hold packets that arrive before its first `DataReceived` subscriber and deliver them to it in
order, as `LiveKitRoomTransport` does.
