namespace NuanceLabs.Net.Realtime.Transport;

/// <summary>
/// Joins a conversation room with the address and participant token from the <c>admitted</c> event.
/// </summary>
public interface IRoomConnector
{
    /// <summary>
    /// Connects to the room and returns its transport. The caller owns the returned transport.
    /// </summary>
    Task<IRoomTransport> ConnectAsync(RoomJoinInfo join, CancellationToken cancellationToken = default);
}
