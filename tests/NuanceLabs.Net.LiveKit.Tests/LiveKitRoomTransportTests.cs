using NuanceLabs.Net.Realtime.Transport;
using DisconnectReason = LiveKit.Proto.DisconnectReason;

namespace NuanceLabs.Net.LiveKit.Tests;

public sealed class LiveKitRoomTransportTests : IDisposable
{
    private readonly FakeLiveKitRoom _room = new() { IsConnected = true, HasLocalParticipant = true };

    public void Dispose() => _room.Dispose();

    [Fact]
    public void DataReceivedMapsTopicPayloadAndIdentity()
    {
        var transport = new LiveKitRoomTransport(_room);
        object? sender = null;
        RoomDataReceivedEventArgs? received = null;
        transport.DataReceived += (s, e) => (sender, received) = (s, e);

        _room.RaiseData([1, 2, 3], "nuance.events", "participant-1");

        Assert.Same(transport, sender);
        Assert.NotNull(received);
        Assert.Equal("nuance.events", received.Topic);
        Assert.Equal(new byte[] { 1, 2, 3 }, received.Payload.ToArray());
        Assert.Equal("participant-1", received.ParticipantIdentity);
    }

    [Fact]
    public void DataReceivedWithoutParticipantHasNullIdentity()
    {
        var transport = new LiveKitRoomTransport(_room);
        RoomDataReceivedEventArgs? received = null;
        transport.DataReceived += (_, e) => received = e;

        _room.RaiseData([7], "nuance.events", null);

        Assert.NotNull(received);
        Assert.Null(received.ParticipantIdentity);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void DataReceivedWithoutTopicHasNullTopic(string? topic)
    {
        var transport = new LiveKitRoomTransport(_room);
        RoomDataReceivedEventArgs? received = null;
        transport.DataReceived += (_, e) => received = e;

        _room.RaiseData([7], topic, "participant-1");

        Assert.NotNull(received);
        Assert.Null(received.Topic);
    }

    [Fact]
    public async Task DisconnectedIsRaisedOnce()
    {
        _room.RaiseDisconnectedOnDisconnect = true;
        var transport = new LiveKitRoomTransport(_room);
        var reasons = new List<string?>();
        transport.Disconnected += (_, e) => reasons.Add(e.Reason);

        _room.RaiseDisconnected(DisconnectReason.ServerShutdown);
        _room.RaiseDisconnected(DisconnectReason.RoomDeleted);
        await transport.DisconnectAsync();
        await transport.DisposeAsync();

        Assert.Equal([nameof(DisconnectReason.ServerShutdown)], reasons);
    }

    [Fact]
    public async Task DisconnectAsyncLeavesTheRoomAndRaisesDisconnected()
    {
        var transport = new LiveKitRoomTransport(_room);
        var reasons = new List<string?>();
        transport.Disconnected += (_, e) => reasons.Add(e.Reason);

        await transport.DisconnectAsync();

        Assert.Equal(1, _room.DisconnectCalls);
        Assert.Equal([nameof(DisconnectReason.ClientInitiated)], reasons);
    }

    [Fact]
    public async Task PublishDataAsyncPublishesReliablyOnTheTopic()
    {
        var transport = new LiveKitRoomTransport(_room);

        await transport.PublishDataAsync("nuance.events", new byte[] { 4, 5 });

        var (data, options) = Assert.Single(_room.Published);
        Assert.Equal(new byte[] { 4, 5 }, data);
        Assert.True(options.Reliable);
        Assert.Equal("nuance.events", options.Topic);
    }

    [Fact]
    public async Task SendTextStreamAsyncSendsTheTextOnTheTopic()
    {
        var transport = new LiveKitRoomTransport(_room);

        await transport.SendTextStreamAsync("nuance.events", "{\"type\":\"large\"}");

        var (text, topic) = Assert.Single(_room.TextsSent);
        Assert.Equal("{\"type\":\"large\"}", text);
        Assert.Equal("nuance.events", topic);
    }

    [Fact]
    public async Task ACancelledTokenStopsSendsBeforeTheyStart()
    {
        var transport = new LiveKitRoomTransport(_room);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.SendTextStreamAsync("nuance.events", "text", cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.PublishDataAsync("nuance.events", new byte[] { 1 }, cts.Token));
        Assert.Empty(_room.TextsSent);
        Assert.Empty(_room.Published);
    }

    [Fact]
    public async Task CancellingDuringAPublishWaitsForThePublish()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _room.PendingSend = pending.Task;
        var transport = new LiveKitRoomTransport(_room);
        using var cts = new CancellationTokenSource();

        var publish = transport.PublishDataAsync("nuance.events", new byte[] { 1 }, cts.Token);
        var send = transport.SendTextStreamAsync("nuance.events", "text", cts.Token);
        await cts.CancelAsync();
        await Task.Delay(20);

        Assert.False(publish.IsCompleted);
        Assert.False(send.IsCompleted);
        pending.SetResult();
        await publish;
        await send;
    }

    [Fact]
    public void PacketsBeforeTheFirstSubscriberAreDeliveredInOrderWhenItAttaches()
    {
        var transport = new LiveKitRoomTransport(_room);
        _room.RaiseData([1], "nuance.events", "participant-1");
        _room.RaiseData([2], "nuance.events", "participant-1");
        var received = new List<byte>();

        transport.DataReceived += (_, e) => received.Add(e.Payload.Span[0]);
        _room.RaiseData([3], "nuance.events", "participant-1");

        Assert.Equal(new byte[] { 1, 2, 3 }, received);
    }

    [Fact]
    public void HeldPacketsBeyondTheLimitDropTheOldest()
    {
        var transport = new LiveKitRoomTransport(_room);
        for (var i = 0; i < 300; i++)
        {
            _room.RaiseData(BitConverter.GetBytes(i), "nuance.events", null);
        }

        var received = new List<int>();
        transport.DataReceived += (_, e) => received.Add(BitConverter.ToInt32(e.Payload.Span));

        Assert.Equal(Enumerable.Range(44, 256), received);
    }

    [Fact]
    public void HeldPacketsGoOnlyToTheFirstSubscriber()
    {
        var transport = new LiveKitRoomTransport(_room);
        _room.RaiseData([1], "nuance.events", null);
        var first = 0;
        var second = 0;

        transport.DataReceived += (_, _) => first++;
        transport.DataReceived += (_, _) => second++;

        Assert.Equal(1, first);
        Assert.Equal(0, second);
    }

    [Fact]
    public async Task CallsBeforeALocalParticipantExistsThrow()
    {
        _room.HasLocalParticipant = false;
        var transport = new LiveKitRoomTransport(_room);

        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.PublishDataAsync("t", new byte[] { 1 }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.SendTextStreamAsync("t", "text"));
        Assert.Empty(_room.Published);
        Assert.Empty(_room.TextsSent);
    }

    [Fact]
    public async Task DisposeAsyncDisconnectsAConnectedRoomAndDisposesIt()
    {
        var transport = new LiveKitRoomTransport(_room);
        var disconnects = 0;
        transport.Disconnected += (_, _) => disconnects++;

        await transport.DisposeAsync();
        await transport.DisposeAsync();

        Assert.Equal(1, _room.DisconnectCalls);
        Assert.Equal(1, _room.DisposeCalls);
        Assert.Equal(1, disconnects);
        Assert.Equal(0, _room.DataSubscriberCount);
    }

    [Fact]
    public async Task DisposeAsyncSkipsDisconnectWhenTheRoomIsNotConnected()
    {
        _room.IsConnected = false;
        var transport = new LiveKitRoomTransport(_room);

        await transport.DisposeAsync();

        Assert.Equal(0, _room.DisconnectCalls);
        Assert.Equal(1, _room.DisposeCalls);
    }

    [Fact]
    public async Task CallsAfterDisposeThrow()
    {
        var transport = new LiveKitRoomTransport(_room);
        await transport.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.PublishDataAsync("t", new byte[] { 1 }));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.SendTextStreamAsync("t", "text"));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.DisconnectAsync());
    }
}
