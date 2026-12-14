namespace NuanceLabs.Net.Realtime.Transport;

/// <summary>
/// Why the room connection ended.
/// </summary>
public sealed class RoomDisconnectedEventArgs : EventArgs
{
    /// <summary>
    /// Creates the event arguments.
    /// </summary>
    public RoomDisconnectedEventArgs(string? reason) => Reason = reason;

    /// <summary>The transport's reason text, when it gave one.</summary>
    public string? Reason { get; }
}
