using LiveKit.Rtc;
using Nuance.Net.LiveKit.Internal;
using Nuance.Net.Realtime.Transport;
using DisconnectReason = LiveKit.Proto.DisconnectReason;

namespace Nuance.Net.LiveKit;

/// <summary>
/// A joined LiveKit room carrying the Nuance Live data channel.
/// </summary>
public sealed class LiveKitRoomTransport : IRoomTransport
{
    private readonly ILiveKitRoom _room;
    private int _disconnectedRaised;
    private int _disposed;

    internal LiveKitRoomTransport(ILiveKitRoom room)
    {
        _room = room;
        _room.DataReceived += OnDataReceived;
        _room.Disconnected += OnDisconnected;
    }

    /// <inheritdoc />
    public event EventHandler<RoomDataReceivedEventArgs>? DataReceived;

    /// <inheritdoc />
    public event EventHandler<RoomDisconnectedEventArgs>? Disconnected;

    /// <summary>
    /// The underlying room, for publishing the microphone and other tracks.
    /// </summary>
    public Room Room => _room.Room;

    /// <inheritdoc />
    public async Task PublishDataAsync(string topic, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ThrowIfUnusable(cancellationToken);
        var options = new DataPublishOptions { Reliable = true, Topic = topic };
        await _room.PublishDataAsync(payload.ToArray(), options).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SendTextStreamAsync(string topic, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfUnusable(cancellationToken);
        await _room.SendTextAsync(text, topic).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();
        await _room.DisconnectAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        RaiseDisconnected(DisconnectReason.ClientInitiated);
    }

    /// <summary>
    /// Leaves the room if it is still connected and releases it. Later calls throw <see cref="ObjectDisposedException"/>.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            if (_room.IsConnected)
            {
                await _room.DisconnectAsync().ConfigureAwait(false);
                RaiseDisconnected(DisconnectReason.ClientInitiated);
            }
        }
        finally
        {
            _room.DataReceived -= OnDataReceived;
            _room.Disconnected -= OnDisconnected;
            _room.Dispose();
        }
    }

    private void ThrowIfUnusable(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (!_room.HasLocalParticipant)
        {
            throw new InvalidOperationException("The room has no local participant yet; connect it first.");
        }
    }

    private void OnDataReceived(object? sender, LiveKitDataPacket packet)
    {
        var topic = string.IsNullOrEmpty(packet.Topic) ? null : packet.Topic;
        DataReceived?.Invoke(this, new RoomDataReceivedEventArgs(topic, packet.Data, packet.ParticipantIdentity));
    }

    private void OnDisconnected(object? sender, DisconnectReason reason) => RaiseDisconnected(reason);

    private void RaiseDisconnected(DisconnectReason reason)
    {
        if (Interlocked.Exchange(ref _disconnectedRaised, 1) == 0)
        {
            Disconnected?.Invoke(this, new RoomDisconnectedEventArgs(reason.ToString()));
        }
    }
}
