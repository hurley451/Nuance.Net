namespace NuanceLabs.Net.LiveKit.Internal;

internal sealed record LiveKitDataPacket(byte[] Data, string? Topic, string? ParticipantIdentity);
