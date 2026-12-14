namespace NuanceLabs.Net.Realtime.Transport;

/// <summary>
/// One data packet received in the room.
/// </summary>
public sealed class RoomDataReceivedEventArgs : EventArgs
{
    /// <summary>
    /// Creates the event arguments.
    /// </summary>
    public RoomDataReceivedEventArgs(string? topic, ReadOnlyMemory<byte> payload, string? participantIdentity)
    {
        Topic = topic;
        Payload = payload;
        ParticipantIdentity = participantIdentity;
    }

    /// <summary>The packet's topic, or <see langword="null"/> when it had none.</summary>
    public string? Topic { get; }

    /// <summary>The packet's bytes.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>The sender's identity, or <see langword="null"/> when the server sent it.</summary>
    public string? ParticipantIdentity { get; }
}
