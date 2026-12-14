using LiveKit.Rtc;
using NuanceLabs.Net.LiveKit.Internal;
using NuanceLabs.Net.Realtime.Transport;

namespace NuanceLabs.Net.LiveKit;

/// <summary>
/// Joins conversation rooms with the Livekit.Rtc.Dotnet client.
/// </summary>
public sealed class LiveKitRoomConnector : IRoomConnector
{
    private readonly LiveKitConnectorOptions _options;
    private readonly Func<ILiveKitRoom> _roomFactory;

    /// <summary>
    /// Creates a connector.
    /// </summary>
    /// <param name="options">Room creation options; <see langword="null"/> uses the defaults.</param>
    public LiveKitRoomConnector(LiveKitConnectorOptions? options = null)
        : this(options, static () => new LiveKitRoomAdapter(new Room()))
    {
    }

    internal LiveKitRoomConnector(LiveKitConnectorOptions? options, Func<ILiveKitRoom> roomFactory)
    {
        _options = options ?? new LiveKitConnectorOptions();
        _roomFactory = roomFactory;
    }

    /// <summary>
    /// Creates a <see cref="Room"/>, applies <see cref="LiveKitConnectorOptions.ConfigureRoom"/>, connects it and
    /// returns its <see cref="LiveKitRoomTransport"/>. When the connection fails the room is disposed and the
    /// exception is rethrown.
    /// </summary>
    public async Task<IRoomTransport> ConnectAsync(RoomJoinInfo join, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(join);
        cancellationToken.ThrowIfCancellationRequested();

        var room = _roomFactory();
        LiveKitRoomTransport? transport = null;
        try
        {
            _options.ConfigureRoom?.Invoke(room.Room);
            transport = new LiveKitRoomTransport(room);
            await room.ConnectAsync(join.LiveKitUrl, join.Token, _options.RoomOptionsFactory?.Invoke(), cancellationToken)
                .ConfigureAwait(false);
            return transport;
        }
        catch
        {
            if (transport is null)
            {
                room.Dispose();
            }
            else
            {
                await transport.DisposeAsync().ConfigureAwait(false);
            }

            throw;
        }
    }
}
