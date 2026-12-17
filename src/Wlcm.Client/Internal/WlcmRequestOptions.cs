namespace Wlcm;

/// <summary>Keys for per-request state carried in <see cref="HttpRequestMessage.Options"/>.</summary>
internal static class WlcmRequestOptions
{
    /// <summary>The credentials a request is signed with, resolved at send time.</summary>
    public static readonly HttpRequestOptionsKey<WlcmCredentials> Credentials = new("Wlcm.Credentials");

    /// <summary>
    /// Set on every write. One instance per client call: a handler that clones the request to send it again copies the
    /// options by reference, so the copy shares it.
    /// </summary>
    public static readonly HttpRequestOptionsKey<WlcmWriteGuard> WriteGuard = new("Wlcm.WriteGuard");
}

/// <summary>Lets one write reach the network once.</summary>
internal sealed class WlcmWriteGuard
{
    private int _sent;

    /// <summary>True the first time only.</summary>
    public bool TryEnter() => Interlocked.Exchange(ref _sent, 1) == 0;
}
