using LiveKit.Rtc;
using NuanceLabs.Net.Realtime.Transport;

namespace NuanceLabs.Net.LiveKit.Tests;

public sealed class LiveKitRoomConnectorTests
{
    private static readonly RoomJoinInfo Join = new("wss://rooms.example.test", "participant-token");

    [Fact]
    public async Task ConnectAsyncConnectsWithTheJoinInfoAndOptions()
    {
        var room = new FakeLiveKitRoom();
        var roomOptions = new RoomOptions();
        var connector = new LiveKitRoomConnector(new LiveKitConnectorOptions { RoomOptionsFactory = () => roomOptions }, () => room);
        using var cts = new CancellationTokenSource();

        await using var transport = await connector.ConnectAsync(Join, cts.Token);

        Assert.IsType<LiveKitRoomTransport>(transport);
        var connect = Assert.Single(room.Connects);
        Assert.Equal("wss://rooms.example.test", connect.Url);
        Assert.Equal("participant-token", connect.Token);
        Assert.Same(roomOptions, connect.Options);
        Assert.Equal(cts.Token, connect.Token2);
        Assert.Equal(0, room.DisposeCalls);
    }

    [Fact]
    public async Task ConnectAsyncWithoutOptionsPassesNullRoomOptions()
    {
        var room = new FakeLiveKitRoom();
        var connector = new LiveKitRoomConnector(null, () => room);

        await using var transport = await connector.ConnectAsync(Join);

        Assert.Null(Assert.Single(room.Connects).Options);
    }

    [Fact]
    public async Task ConfigureRoomRunsBeforeTheRoomConnects()
    {
        var room = new FakeLiveKitRoom();
        int? connectsSeenByConfigure = null;
        var connector = new LiveKitRoomConnector(
            new LiveKitConnectorOptions { ConfigureRoom = _ => connectsSeenByConfigure = room.Connects.Count },
            () => room);

        await using var transport = await connector.ConnectAsync(Join);

        Assert.Equal(0, connectsSeenByConfigure);
        Assert.Single(room.Connects);
    }

    [Fact]
    public async Task FailedConnectDisposesTheRoomAndRethrows()
    {
        var failure = new InvalidOperationException("connect failed");
        var room = new FakeLiveKitRoom { ConnectFailure = failure };
        var connector = new LiveKitRoomConnector(null, () => room);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => connector.ConnectAsync(Join));

        Assert.Same(failure, thrown);
        Assert.Equal(1, room.DisposeCalls);
        Assert.Equal(0, room.DisconnectCalls);
    }

    [Fact]
    public async Task FailedConfigureRoomDisposesTheRoomAndRethrows()
    {
        var room = new FakeLiveKitRoom();
        var failure = new InvalidOperationException("configure failed");
        var connector = new LiveKitRoomConnector(new LiveKitConnectorOptions { ConfigureRoom = _ => throw failure }, () => room);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => connector.ConnectAsync(Join));

        Assert.Same(failure, thrown);
        Assert.Equal(1, room.DisposeCalls);
        Assert.Empty(room.Connects);
    }
}
