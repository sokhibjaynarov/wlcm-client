namespace Wlcm.Partner;

/// <summary>The partner's own profile (<c>GET /api/v1/partners/me</c>).</summary>
public interface IWlcmPartner
{
    /// <summary>Returns the partner the credentials belong to. Safe to repeat.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmPartner> GetMeAsync(CancellationToken ct = default);
}
