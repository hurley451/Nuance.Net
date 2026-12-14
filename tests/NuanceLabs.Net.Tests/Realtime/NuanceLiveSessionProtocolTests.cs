using System.Text;
using System.Text.Json.Nodes;
using NuanceLabs.Net.Realtime;

namespace NuanceLabs.Net.Tests.Realtime;

public sealed class NuanceLiveSessionProtocolTests
{
    [Fact]
    public async Task ClockPingIsAnsweredInsideTheCallbackBeforeStart()
    {
        var arrived = DateTimeOffset.FromUnixTimeMilliseconds(1_765_400_000_500);
        var replied = DateTimeOffset.FromUnixTimeMilliseconds(1_765_400_000_750);
        await using var kit = SessionTestKit.Create(new NuanceLiveSessionOptions { TimeProvider = new SteppingTimeProvider(arrived, replied) });

        kit.Transport.Receive(NuanceLiveTopics.ClockSync, """{"type":"clock_sync_ping","seq":7,"t0":1765400000.123456}""");

        var pong = Assert.Single(kit.Transport.Sent);
        Assert.Equal(NuanceLiveTopics.ClockSync, pong.Topic);
        Assert.False(pong.AsTextStream);
        Assert.StartsWith("""{"type":"clock_sync_pong","seq":7,"t0":1765400000.123456,""", pong.Text, StringComparison.Ordinal);
        Assert.Equal(1_765_400_000.5, pong.Json["t1"]!.GetValue<double>());
        Assert.Equal(1_765_400_000.75, pong.Json["t2"]!.GetValue<double>());
        Assert.False(kit.Session.IsStarted);
    }

    [Fact]
    public async Task ClockMessageThatIsNotAPingIsIgnored()
    {
        await using var kit = SessionTestKit.Create();

        kit.Transport.Receive(NuanceLiveTopics.ClockSync, """{"type":"something_else","seq":1}""");

        Assert.Empty(kit.Transport.Sent);
    }

    [Fact]
    public async Task OtherTopicsAreIgnored()
    {
        await using var kit = SessionTestKit.Create();

        kit.Transport.Receive("other", """{"type":"session.started","event_id":"evt_x"}""");
        await kit.ReceiveAndWaitAsync("""{"type":"session.quiet.started","event_id":"evt_1"}""", "evt_1");

        Assert.Equal(["evt_1"], kit.Events.Items.Select(e => e.EventId));
        Assert.False(kit.Session.IsStarted);
    }

    [Fact]
    public async Task MessagePartsAreJoinedBeforeRaising()
    {
        await using var kit = SessionTestKit.Create();
        var parts = MessagePartAssemblerTests.Split("""{"type":"session.output_audio.done","event_id":"evt_5","reason":"completed"}""", 3);

        foreach (var part in parts)
        {
            kit.Transport.ReceiveEvent(part.ToJsonString());
        }

        var done = Assert.IsType<OutputAudioDoneEvent>(await kit.Events.WaitForAsync(e => e.EventId == "evt_5"));
        Assert.Equal("completed", done.Reason);
        Assert.Single(kit.Events.Items);
    }

    [Fact]
    public async Task StartedCompletesWithTheEvent()
    {
        await using var kit = SessionTestKit.Create();

        kit.Transport.ReceiveEvent("""{"type":"session.started","event_id":"evt_0","session":{"expires_at":1765400000}}""");
        var started = await kit.Session.Started.WaitAsync(TestTimeouts.Wait);

        Assert.True(kit.Session.IsStarted);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1765400000), started.ExpiresAt);
    }

    [Fact]
    public async Task ClosedCompletesWithSessionClosed()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();

        kit.Transport.ReceiveEvent("""{"type":"session.closed","reason":"close_requested"}""");
        var closed = await kit.Session.Closed.WaitAsync(TestTimeouts.Wait);

        Assert.NotNull(closed);
        Assert.Equal("close_requested", closed.Reason);
    }

    [Fact]
    public async Task ClosedCompletesWithNullOnDisconnect()
    {
        await using var kit = SessionTestKit.Create();

        kit.Transport.RaiseDisconnected("network");
        var closed = await kit.Session.Closed.WaitAsync(TestTimeouts.Wait);

        Assert.Null(closed);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => kit.Session.Started.WaitAsync(TestTimeouts.Wait));
    }

    [Fact]
    public async Task DisposeUnsubscribesWithoutDisconnecting()
    {
        var kit = SessionTestKit.Create();

        await kit.Session.DisposeAsync();

        Assert.False(kit.Transport.HasSubscribers);
        Assert.Equal(0, kit.Transport.DisconnectCalls);
        Assert.Null(await kit.Session.Closed.WaitAsync(TestTimeouts.Wait));
    }

    [Fact]
    public async Task EventsAreRaisedInOrderOneAtATimeUnderConcurrentCallbacks()
    {
        const int Sources = 8;
        const int PerSource = 200;
        await using var kit = SessionTestKit.Create();
        var active = 0;
        var overlapped = false;
        kit.Session.EventReceived += (_, _) =>
        {
            if (Interlocked.Increment(ref active) != 1)
            {
                overlapped = true;
            }

            Interlocked.Decrement(ref active);
        };
        using var gate = new Barrier(Sources);

        var senders = Enumerable.Range(0, Sources).Select(source => Task.Run(() =>
        {
            gate.SignalAndWait(TestTimeouts.Wait);
            for (var i = 0; i < PerSource; i++)
            {
                kit.Transport.ReceiveEvent($$"""{"type":"session.usage.updated","event_id":"{{source}}:{{i}}"}""");
            }
        }));
        await Task.WhenAll(senders).WaitAsync(TestTimeouts.Wait);
        kit.Transport.ReceiveEvent("""{"type":"session.quiet.ended","event_id":"last"}""");
        await kit.Events.WaitForAsync(e => e.EventId == "last");

        Assert.False(overlapped);
        var received = kit.Events.Items.Where(e => e.EventId != "last").Select(e => e.EventId!.Split(':')).ToList();
        Assert.Equal(Sources * PerSource, received.Count);
        foreach (var source in received.GroupBy(id => id[0]))
        {
            Assert.Equal(Enumerable.Range(0, PerSource), source.Select(id => int.Parse(id[1], System.Globalization.CultureInfo.InvariantCulture)));
        }
    }

    [Fact]
    public async Task ThrowingEventHandlerIsReportedAndThePumpGoesOn()
    {
        await using var kit = SessionTestKit.Create();
        kit.Session.EventReceived += (_, e) =>
        {
            if (e.EventId == "evt_1")
            {
                throw new InvalidOperationException("handler failed");
            }
        };

        kit.Transport.ReceiveEvent("""{"type":"info","event_id":"evt_1"}""");
        await kit.ReceiveAndWaitAsync("""{"type":"info","event_id":"evt_2"}""", "evt_2");

        var error = await kit.Errors.WaitForAsync(_ => true);
        Assert.Equal("handler failed", error.Message);
    }

    [Fact]
    public async Task EverySendThrowsBeforeStart()
    {
        await using var kit = SessionTestKit.Create();
        var session = kit.Session;

        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SendAsync(new JsonObject { ["type"] = "response.create" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.CreateResponseAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.AppendAsync(AppendKind.Thinking, "x"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SendUserMessageAsync("x"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.InterruptAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.HoldFloorAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ReleaseFloorAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.MuteUserAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.UnmuteUserAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SetToolsAsync([]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SendToolResultAsync("call_1", ToolOutput.Text("x")));
        await session.CloseAsync();
        Assert.Empty(kit.Transport.Sent);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task EventsOverOnePacketGoAsATextStream(int extraBytes, bool expectStream)
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        var overhead = Encoding.UTF8.GetByteCount(new JsonObject { ["type"] = "pad", ["pad"] = string.Empty }.ToJsonString());
        var message = new JsonObject { ["type"] = "pad", ["pad"] = new string('a', 64_000 - overhead + extraBytes) };

        await kit.Session.SendAsync(message);

        var sent = Assert.Single(kit.Transport.Sent);
        Assert.Equal(NuanceLiveTopics.Events, sent.Topic);
        Assert.Equal(expectStream, sent.AsTextStream);
        Assert.Equal(64_000 + extraBytes, Encoding.UTF8.GetByteCount(sent.Text));
    }

    [Fact]
    public async Task SendHelpersWriteTheDocumentedJson()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        var session = kit.Session;

        await session.CreateResponseAsync();
        await session.CreateResponseAsync("Tell them their order has shipped.");
        await session.AppendAsync(AppendKind.Thinking, "The user just scored a goal: it's 2 to 1.");
        await session.AppendAsync(AppendKind.Instructions, "Ask about the trip.", "del_1", WhileSpeaking.Finish);
        await session.AppendAsync(AppendKind.Commentary, "Score.", whileSpeaking: WhileSpeaking.Revise);
        await session.SendUserMessageAsync("Can you make it Friday instead?");
        await session.InterruptAsync();
        await session.HoldFloorAsync();
        await session.HoldFloorAsync(30, "The user is reading the results.", false);
        await session.ReleaseFloorAsync();
        await session.MuteUserAsync();
        await session.UnmuteUserAsync();
        await session.CloseAsync();

        Assert.Equal(
            [
                """{"type":"response.create"}""",
                """{"type":"response.create","response":{"instructions":"Tell them their order has shipped."}}""",
                """{"type":"session.thinking.append","delegation_id":null,"content":"The user just scored a goal: it's 2 to 1."}""",
                """{"type":"session.instructions.append","delegation_id":"del_1","content":"Ask about the trip.","while_speaking":"finish"}""",
                """{"type":"session.commentary.append","delegation_id":null,"content":"Score.","while_speaking":"revise"}""",
                """{"type":"response.item.create","item":{"type":"message","role":"user","content":"Can you make it Friday instead?"}}""",
                """{"type":"response.create"}""",
                """{"type":"session.output_audio.interrupt"}""",
                """{"type":"session.floor.hold"}""",
                """{"type":"session.floor.hold","seconds":30,"reason":"The user is reading the results.","ends_on_speech":false}""",
                """{"type":"session.floor.release"}""",
                """{"type":"session.input_audio.mute"}""",
                """{"type":"session.input_audio.unmute"}""",
                """{"type":"session.close"}""",
            ],
            kit.Transport.Sent.Select(s => s.Text));
        Assert.All(kit.Transport.Sent, s => Assert.Equal(NuanceLiveTopics.Events, s.Topic));
    }

    [Fact]
    public async Task SetToolsSendsSessionUpdate()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        var tool = new NuanceLabs.Net.Tools.NuanceTool
        {
            Name = "get_weather",
            Description = "Looks up the current weather in a city.",
            Parameters = new JsonObject { ["type"] = "object" },
        };

        await kit.Session.SetToolsAsync([tool]);

        var sent = Assert.Single(kit.Transport.Sent);
        Assert.False(sent.AsTextStream);
        Assert.Equal(
            """{"type":"session.update","session":{"delegation":{"type":"responses","responses":{"tools":[{"type":"function","name":"get_weather","description":"Looks up the current weather in a city.","parameters":{"type":"object"}}]}}}}""",
            sent.Text);
    }

    [Fact]
    public async Task HeldSessionRaisesEventsOnlyAfterStartAndInOrder()
    {
        var transport = new FakeRoomTransport();
        await using var session = new NuanceLiveSession(transport, new NuanceLiveSessionOptions { AutoStart = false });

        transport.ReceiveEvent("""{"type":"session.started","event_id":"evt_0","session":{}}""");
        transport.ReceiveEvent("""{"type":"session.quiet.started","event_id":"evt_1"}""");
        transport.Receive(NuanceLiveTopics.ClockSync, """{"type":"clock_sync_ping","seq":7,"t0":1765400000.123456}""");
        await Task.Delay(50);

        Assert.Equal(NuanceLiveTopics.ClockSync, Assert.Single(transport.Sent).Topic);
        Assert.False(session.Started.IsCompleted);

        var events = new Recorder<LiveEvent>();
        session.EventReceived += events.Add;
        session.Start();
        session.Start();
        await events.WaitForAsync(e => e.EventId == "evt_1");

        Assert.Equal(["evt_0", "evt_1"], events.Items.Select(e => e.EventId));
        Assert.True(session.IsStarted);
    }

    [Fact]
    public async Task StartAfterDisposeThrows()
    {
        var session = new NuanceLiveSession(new FakeRoomTransport(), new NuanceLiveSessionOptions { AutoStart = false });
        await session.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(session.Start);
    }

    [Fact]
    public async Task SizeLimitsAreChecked()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        var session = kit.Session;
        var huge = new NuanceLabs.Net.Tools.NuanceTool
        {
            Name = "big",
            Description = "Big.",
            Parameters = new JsonObject { ["type"] = "object", ["description"] = new string('a', 64_000) },
        };

        await Assert.ThrowsAsync<ArgumentException>(() => session.CreateResponseAsync(new string('a', 2_001)));
        await Assert.ThrowsAsync<ArgumentException>(() => session.AppendAsync(AppendKind.Thinking, new string('a', 2_001)));
        await Assert.ThrowsAsync<ArgumentException>(() => session.SendUserMessageAsync(new string('a', 24_001)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => session.HoldFloorAsync(0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => session.HoldFloorAsync(3_601));
        await Assert.ThrowsAsync<ArgumentException>(() => session.HoldFloorAsync(reason: new string('a', 201)));
        await Assert.ThrowsAsync<ArgumentException>(() => session.SetToolsAsync([huge]));
        Assert.Empty(kit.Transport.Sent);

        await session.CreateResponseAsync(new string('a', 2_000));
        await session.AppendAsync(AppendKind.Thinking, new string('a', 2_000));
        await session.HoldFloorAsync(1, new string('a', 200));
        await session.HoldFloorAsync(3_600);
        Assert.Equal(4, kit.Transport.Sent.Count);
    }
}
