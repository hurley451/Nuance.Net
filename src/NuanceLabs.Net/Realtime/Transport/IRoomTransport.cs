namespace NuanceLabs.Net.Realtime.Transport;

/// <summary>
/// A joined conversation room: the data channel the Nuance Live events travel on.
/// Implementations wrap a LiveKit client for one platform.
/// </summary>
public interface IRoomTransport : IAsyncDisposable
{
    /// <summary>
    /// Raised for each data packet another participant publishes, on any topic.
    /// Implementations may raise it from any thread. Implementations should hold packets that arrive before the first
    /// subscriber attaches and deliver them to it in order, so the session's first events are not lost.
    /// </summary>
    event EventHandler<RoomDataReceivedEventArgs>? DataReceived;

    /// <summary>
    /// Raised once when the room connection ends, for any reason.
    /// </summary>
    event EventHandler<RoomDisconnectedEventArgs>? Disconnected;

    /// <summary>
    /// Publishes one reliable, ordered data packet on <paramref name="topic"/>.
    /// </summary>
    Task PublishDataAsync(string topic, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends <paramref name="text"/> as one text stream on <paramref name="topic"/>, for an event too large for one packet.
    /// </summary>
    Task SendTextStreamAsync(string topic, string text, CancellationToken cancellationToken = default);

    /// <summary>
    /// Leaves the room.
    /// </summary>
    Task DisconnectAsync(CancellationToken cancellationToken = default);
}
