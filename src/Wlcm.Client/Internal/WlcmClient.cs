using Wlcm.Partner;

namespace Wlcm;

internal sealed class WlcmClient(WlcmTransport transport) : IWlcmClient
{
    public IWlcmPartner Partner { get; } = new WlcmPartnerApi(transport);
}
