namespace Wlcm;

/// <summary>Keys for per-request state carried in <see cref="HttpRequestMessage.Options"/>.</summary>
internal static class WlcmRequestOptions
{
    /// <summary>The credentials a request is signed with, resolved at send time.</summary>
    public static readonly HttpRequestOptionsKey<WlcmCredentials> Credentials = new("Wlcm.Credentials");
}
