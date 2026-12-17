namespace Wlcm.Partner;

internal sealed class WlcmPartnerApi(WlcmTransport transport) : IWlcmPartner
{
    public Task<WlcmPartner> GetMeAsync(CancellationToken ct = default)
        => transport.SendAsync(HttpMethod.Get, WlcmPaths.Me, null, WlcmJsonContext.Default.WlcmPartner, ct);
}
