using LiveKit.Rtc;

namespace NuanceLabs.Net.LiveKit;

/// <summary>
/// Options for <see cref="LiveKitRoomConnector"/>.
/// </summary>
public sealed class LiveKitConnectorOptions
{
    /// <summary>
    /// Creates the <see cref="RoomOptions"/> for each connection. When <see langword="null"/>, the library defaults apply.
    /// </summary>
    public Func<RoomOptions>? RoomOptionsFactory { get; set; }

    /// <summary>
    /// Runs after the <see cref="Room"/> is created and before it connects, for example to attach track handlers.
    /// </summary>
    public Action<Room>? ConfigureRoom { get; set; }
}
