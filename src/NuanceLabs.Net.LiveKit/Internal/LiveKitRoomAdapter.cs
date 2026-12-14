using LiveKit.Rtc;
using DisconnectReason = LiveKit.Proto.DisconnectReason;

namespace NuanceLabs.Net.LiveKit.Internal;

internal sealed class LiveKitRoomAdapter : ILiveKitRoom
{
    public LiveKitRoomAdapter(Room room)
    {
        Room = room;
        Room.DataReceived += OnDataReceived;
        Room.Disconnected += OnDisconnected;
    }

    public event EventHandler<LiveKitDataPacket>? DataReceived;

    public event EventHandler<DisconnectReason>? Disconnected;

    public Room Room { get; }

    public bool IsConnected => Room.IsConnected;

    public bool HasLocalParticipant => Room.LocalParticipant is not null;

    public Task ConnectAsync(string url, string token, RoomOptions? options, CancellationToken cancellationToken) =>
        Room.ConnectAsync(url, token, options, cancellationToken);

    public Task PublishDataAsync(byte[] data, DataPublishOptions options) =>
        LocalParticipant().PublishDataAsync(data, options);

    public Task SendTextAsync(string text, string topic) =>
        LocalParticipant().SendTextAsync(text, topic);

    public Task DisconnectAsync() => Room.DisconnectAsync();

    public void Dispose()
    {
        Room.DataReceived -= OnDataReceived;
        Room.Disconnected -= OnDisconnected;
        Room.Dispose();
    }

    private LocalParticipant LocalParticipant() =>
        Room.LocalParticipant ?? throw new InvalidOperationException("The room has no local participant yet.");

    private void OnDataReceived(object? sender, DataReceivedEventArgs e) =>
        DataReceived?.Invoke(this, new LiveKitDataPacket(e.Data, e.Topic, e.Participant?.Identity));

    private void OnDisconnected(object? sender, DisconnectReason reason) => Disconnected?.Invoke(this, reason);
}
