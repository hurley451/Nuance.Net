namespace NuanceLabs.Net;

/// <summary>
/// Settings shared by <see cref="NuanceServerClient"/> and <see cref="NuanceConversationClient"/>.
/// </summary>
public sealed class NuanceClientOptions
{
    /// <summary>
    /// Where the API lives. A trailing slash is optional. It must use https, except on a loopback host
    /// (localhost, 127.0.0.1, ::1), where http is allowed; clients throw <see cref="ArgumentException"/> otherwise.
    /// </summary>
    public Uri BaseAddress { get; set; } = new("https://api.nuancelabs.ai/");
}
