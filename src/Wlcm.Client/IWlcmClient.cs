using Wlcm.Orders;
using Wlcm.Partner;

namespace Wlcm;

/// <summary>Entry point to the WLCM partner API.</summary>
public interface IWlcmClient
{
    /// <summary>The calling partner's own profile.</summary>
    IWlcmPartner Partner { get; }

    /// <summary>One-off payment orders and hosted payment links.</summary>
    IWlcmOrders Orders { get; }
}
