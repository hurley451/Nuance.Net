namespace Nuance.Net;

/// <summary>
/// Settings shared by <see cref="NuanceServerClient"/> and <see cref="NuanceConversationClient"/>.
/// </summary>
public sealed class NuanceClientOptions
{
    /// <summary>Where the API lives. A trailing slash is optional.</summary>
    public Uri BaseAddress { get; set; } = new("https://api.nuancelabs.ai/");
}
