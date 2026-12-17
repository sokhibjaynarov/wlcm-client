namespace Wlcm;

/// <summary>Creates clients for credentials known only at runtime (for example, one merchant per tenant).</summary>
public interface IWlcmClientFactory
{
    /// <summary>Creates a client that signs every request with <paramref name="credentials"/>.</summary>
    /// <exception cref="ArgumentException">The key or the secret is empty.</exception>
    IWlcmClient Create(WlcmCredentials credentials);
}
