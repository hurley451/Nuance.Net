namespace NuanceLabs.Net.Realtime.Transport;

/// <summary>
/// Where and how to join a conversation room.
/// </summary>
/// <param name="LiveKitUrl">The LiveKit server to join, from the <c>admitted</c> event's <c>livekit_url</c>.</param>
/// <param name="Token">The participant token, from the <c>admitted</c> event's <c>token</c>.</param>
public sealed record RoomJoinInfo(string LiveKitUrl, string Token)
{
    /// <inheritdoc />
    public override string ToString() => $"RoomJoinInfo {{ LiveKitUrl = {LiveKitUrl} }}";
}
