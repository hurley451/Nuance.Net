using LiveKit.Rtc;
using NuanceLabs.Net.LiveKit.Internal;
using DisconnectReason = LiveKit.Proto.DisconnectReason;

namespace NuanceLabs.Net.LiveKit.Tests;

internal sealed class FakeLiveKitRoom : ILiveKitRoom
{
    public event EventHandler<LiveKitDataPacket>? DataReceived;

    public event EventHandler<DisconnectReason>? Disconnected;

    public Room Room => null!;

    public bool IsConnected { get; set; }

    public bool HasLocalParticipant { get; set; }

    public Exception? ConnectFailure { get; set; }

    public Task? PendingSend { get; set; }

    public bool RaiseDisconnectedOnDisconnect { get; set; }

    public List<(string Url, string Token, RoomOptions? Options, CancellationToken Token2)> Connects { get; } = [];

    public List<(byte[] Data, DataPublishOptions Options)> Published { get; } = [];

    public List<(string Text, string Topic)> TextsSent { get; } = [];

    public int DisconnectCalls { get; private set; }

    public int DisposeCalls { get; private set; }

    public int DataSubscriberCount => DataReceived?.GetInvocationList().Length ?? 0;

    public Task ConnectAsync(string url, string token, RoomOptions? options, CancellationToken cancellationToken)
    {
        Connects.Add((url, token, options, cancellationToken));
        if (ConnectFailure is not null)
        {
            return Task.FromException(ConnectFailure);
        }

        IsConnected = true;
        HasLocalParticipant = true;
        return Task.CompletedTask;
    }

    public Task PublishDataAsync(byte[] data, DataPublishOptions options)
    {
        Published.Add((data, options));
        return PendingSend ?? Task.CompletedTask;
    }

    public Task SendTextAsync(string text, string topic)
    {
        TextsSent.Add((text, topic));
        return PendingSend ?? Task.CompletedTask;
    }

    public Task DisconnectAsync()
    {
        DisconnectCalls++;
        IsConnected = false;
        if (RaiseDisconnectedOnDisconnect)
        {
            RaiseDisconnected(DisconnectReason.ClientInitiated);
        }

        return Task.CompletedTask;
    }

    public void Dispose() => DisposeCalls++;

    public void RaiseData(byte[] data, string? topic, string? identity) =>
        DataReceived?.Invoke(this, new LiveKitDataPacket(data, topic, identity));

    public void RaiseDisconnected(DisconnectReason reason) => Disconnected?.Invoke(this, reason);
}
