# Running a conversation

`NuanceLiveConversation` runs one conversation from .NET with a session token: it creates the conversation, keeps
its events feed open (which keeps the conversation alive), joins the room when the conversation is admitted, and
returns the `EndedEvent` when it ends.

```csharp
using LiveKit.Rtc;
using NuanceLabs.Net;
using NuanceLabs.Net.LiveKit;
using NuanceLabs.Net.Realtime;
using System.Text.Json.Nodes;

using var http = new HttpClient();
var client = new NuanceConversationClient(http, sessionToken);
var conversation = new NuanceLiveConversation(client, new LiveKitRoomConnector());

AudioSource? microphone = null;
conversation.RouteEventReceived += (_, e) => Console.WriteLine($"conversation: {e.Type}");
conversation.SessionReady = async (session, transport, ct) =>
{
    session.EventReceived += (_, e) => Console.WriteLine($"live: {e.Type}");
    session.ToolHandler = (call, ct) => Task.FromResult(call.Name switch
    {
        "find_order" when call.Arguments?["number"]?.GetValue<string>() is { } number
            => ToolOutput.Json(new JsonObject { ["number"] = number, ["status"] = "shipped" }),
        _ => ToolOutput.Error("I can't do that."),
    });
    microphone = await PublishMicrophoneAsync(((LiveKitRoomTransport)transport).Room, ct);
};

var ended = await conversation.RunAsync(cancellationToken);
Console.WriteLine($"ended: {ended?.Reason}");
```

## SessionReady

`SessionReady` runs once the room is joined and before the session raises any event, so handlers set there see the
session's first events. Events that arrive meanwhile are held and raised in order once it returns.

For the same reason, do not await `session.Started` or send events inside `SessionReady`; send them once
`SessionStartedEvent` arrives.

## Cancelling

Cancelling `RunAsync` before the room is joined abandons the conversation, which frees its place under your limit at
once. Cancelling after the room is joined hangs up and leaves the room. Either way the abandon or hang-up waits
at most `NuanceLiveConversationOptions.HangUpTimeout` (5 seconds by default).

## The microphone

`session.started` arrives only once the persona can hear the user's microphone, and may never come without one. The
host must publish an audio track to the room and keep sending audio for the whole conversation, silence included.

`NuanceLiveConversation` joins the room's data channel only. Reach the LiveKit `Room` through
`LiveKitRoomTransport.Room` in `SessionReady` and publish the track there. With Livekit.Rtc.Dotnet:

```csharp
using LiveKit.Rtc;

static async Task<AudioSource> PublishMicrophoneAsync(Room room, CancellationToken ct)
{
    var microphone = new AudioSource(48_000, 1);
    var track = LocalAudioTrack.Create("microphone", microphone);
    var options = new TrackPublishOptions { Source = LiveKit.Proto.TrackSource.SourceMicrophone };
    await room.LocalParticipant!.PublishTrackAsync(track, options, ct);
    return microphone;
}
```

Then feed `microphone` 10 ms frames of 16-bit samples for as long as the conversation runs, for example
`await microphone.CaptureFrameAsync(new AudioFrame(samples, 48_000, 1, 480), ct)`. Capture with echo cancellation on,
or the persona hears itself through the speaker.

## Options

`NuanceLiveConversationOptions` sets:

- `Request`: the `CreateConversationRequest`, such as the person's time zone or `MaxSessionSeconds`.
- `Follow`: how the events feed is polled (`ConversationFollowOptions`: poll timeout, retry delay, and how many
  failed polls in a row stop following before the room is ready).
- `Session`: the `NuanceLiveSessionOptions` for the Live session.
- `HangUpTimeout`: how long a cancelled run waits for the hang-up.

## Single routes

`NuanceConversationClient` also exposes the session-token routes one by one: `CreateConversationAsync`,
`GetConversationAsync`, `GetEventsAsync` and `FollowAsync` for the events feed, and `AbandonAsync`.
