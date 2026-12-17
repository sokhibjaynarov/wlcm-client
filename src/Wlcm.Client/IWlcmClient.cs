using Wlcm.Checkout;
using Wlcm.Orders;
using Wlcm.Partner;
using Wlcm.Subscriptions;
using Wlcm.Webhooks;

namespace Wlcm;

/// <summary>Entry point to the WLCM partner API.</summary>
public interface IWlcmClient
{
    /// <summary>The calling partner's own profile.</summary>
    IWlcmPartner Partner { get; }

    /// <summary>One-off payment orders and hosted payment links.</summary>
    IWlcmOrders Orders { get; }

    /// <summary>Recurring card charges the partner schedules itself.</summary>
    IWlcmSubscriptions Subscriptions { get; }

    /// <summary>Hosted checkout: create an order and get the payment page.</summary>
    IWlcmCheckout Checkout { get; }

    /// <summary>Webhook registration and the delivery log.</summary>
    IWlcmWebhooks Webhooks { get; }
}
