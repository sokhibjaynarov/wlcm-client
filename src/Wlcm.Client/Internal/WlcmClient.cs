using Wlcm.Checkout;
using Wlcm.Fiscalization;
using Wlcm.Orders;
using Wlcm.Partner;
using Wlcm.Split;
using Wlcm.Subscriptions;
using Wlcm.Webhooks;

namespace Wlcm;

internal sealed class WlcmClient(WlcmTransport transport) : IWlcmClient
{
    public IWlcmPartner Partner { get; } = new WlcmPartnerApi(transport);

    public IWlcmOrders Orders { get; } = new WlcmOrdersClient(transport);

    public IWlcmSubscriptions Subscriptions { get; } = new WlcmSubscriptionsClient(transport);

    public IWlcmCheckout Checkout { get; } = new WlcmCheckoutClient(transport);

    public IWlcmWebhooks Webhooks { get; } = new WlcmWebhooksClient(transport);

#pragma warning disable WLCM0001 // The implementation is part of the experimental surface.
    public IWlcmFiscalization Fiscalization { get; } = new WlcmFiscalizationClient(transport);

    public IWlcmSplit Split { get; } = new WlcmSplitClient(transport);
#pragma warning restore WLCM0001
}
