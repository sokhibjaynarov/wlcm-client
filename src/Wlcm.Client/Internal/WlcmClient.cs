using Wlcm.Checkout;
using Wlcm.Orders;
using Wlcm.Partner;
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
}
