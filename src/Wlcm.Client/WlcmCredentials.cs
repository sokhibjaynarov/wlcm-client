namespace Wlcm;

/// <summary>API key and secret issued by WLCM onboarding.</summary>
/// <param name="ApiKey">Public key sent as <c>X-API-Key</c>.</param>
/// <param name="ApiSecret">Secret used to sign requests; never printed or logged.</param>
public sealed record WlcmCredentials(string ApiKey, string ApiSecret)
{
    /// <inheritdoc />
    public override string ToString() => $"WlcmCredentials {{ ApiKey = {ApiKey}, ApiSecret = *** }}";
}
