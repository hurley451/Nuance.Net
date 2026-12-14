using LiveKit.Rtc;
using DisconnectReason = LiveKit.Proto.DisconnectReason;

namespace NuanceLabs.Net.LiveKit.Internal;

internal interface ILiveKitRoom : IDisposable
{
    event EventHandler<LiveKitDataPacket>? DataReceived;

    event EventHandler<DisconnectReason>? Disconnected;

    Room Room { get; }

    bool IsConnected { get; }

    bool HasLocalParticipant { get; }

    Task ConnectAsync(string url, string token, RoomOptions? options, CancellationToken cancellationToken);

    Task PublishDataAsync(byte[] data, DataPublishOptions options);

    Task SendTextAsync(string text, string topic);

    Task DisconnectAsync();
}
