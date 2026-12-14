using LiveKit.Rtc;
using NuanceLabs.Net.LiveKit.Internal;
using NuanceLabs.Net.Realtime.Transport;
using DisconnectReason = LiveKit.Proto.DisconnectReason;

namespace NuanceLabs.Net.LiveKit;

/// <summary>
/// A joined LiveKit room carrying the Nuance Live data channel.
/// </summary>
/// <remarks>
/// Packets that arrive before <see cref="DataReceived"/> has a subscriber are held, up to 256 with the oldest dropped
/// beyond, and delivered in order to the first subscriber.
/// </remarks>
public sealed class LiveKitRoomTransport : IRoomTransport
{
    private const int MaxHeldPackets = 256;

    private readonly ILiveKitRoom _room;
    private readonly Lock _dataGate = new();
    private readonly Queue<RoomDataReceivedEventArgs> _held = new();
    private EventHandler<RoomDataReceivedEventArgs>? _dataReceived;
    private bool _delivering;
    private int _disconnectedRaised;
    private int _disposed;

    internal LiveKitRoomTransport(ILiveKitRoom room)
    {
        _room = room;
        _room.DataReceived += OnDataReceived;
        _room.Disconnected += OnDisconnected;
    }

    /// <inheritdoc />
    public event EventHandler<RoomDataReceivedEventArgs>? DataReceived
    {
        add
        {
            lock (_dataGate)
            {
                _dataReceived += value;
                if (_delivering || _held.Count == 0)
                {
                    return;
                }

                _delivering = true;
            }

            DeliverHeld();
        }

        remove
        {
            lock (_dataGate)
            {
                _dataReceived -= value;
            }
        }
    }

    /// <inheritdoc />
    public event EventHandler<RoomDisconnectedEventArgs>? Disconnected;

    /// <summary>
    /// The underlying room, for publishing the microphone and other tracks.
    /// </summary>
    public Room Room => _room.Room;

    /// <inheritdoc />
    /// <remarks>
    /// <paramref name="cancellationToken"/> is checked before publishing; a publish under way is not abandoned.
    /// </remarks>
    public async Task PublishDataAsync(string topic, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ThrowIfUnusable(cancellationToken);
        var options = new DataPublishOptions { Reliable = true, Topic = topic };
        await _room.PublishDataAsync(payload.ToArray(), options).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// <paramref name="cancellationToken"/> is checked before sending; a send under way is not abandoned.
    /// </remarks>
    public async Task SendTextStreamAsync(string topic, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfUnusable(cancellationToken);
        await _room.SendTextAsync(text, topic).ConfigureAwait(false);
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
            lock (_dataGate)
            {
                _held.Clear();
            }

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
        var args = new RoomDataReceivedEventArgs(topic, packet.Data, packet.ParticipantIdentity);
        lock (_dataGate)
        {
            if (_held.Count == MaxHeldPackets)
            {
                _held.Dequeue();
            }

            _held.Enqueue(args);
            if (_delivering || _dataReceived is null)
            {
                return;
            }

            _delivering = true;
        }

        DeliverHeld();
    }

    private void DeliverHeld()
    {
        try
        {
            while (true)
            {
                RoomDataReceivedEventArgs? args;
                EventHandler<RoomDataReceivedEventArgs>? handler;
                lock (_dataGate)
                {
                    handler = _dataReceived;
                    if (handler is null || !_held.TryDequeue(out args))
                    {
                        _delivering = false;
                        return;
                    }
                }

                handler.Invoke(this, args);
            }
        }
        catch
        {
            lock (_dataGate)
            {
                _delivering = false;
            }

            throw;
        }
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
