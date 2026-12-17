namespace Wlcm.Orders;

/// <summary>One-off payment orders and hosted payment links.</summary>
public interface IWlcmOrders
{
    /// <summary>
    /// Creates an order. No money is taken. <see cref="CreateOrderRequest.ExternalId"/> is unique within the partner,
    /// even after the order is cancelled: a duplicate throws <see cref="WlcmApiException"/> (<c>StatusCode</c> 409,
    /// <c>ErrorCode</c> <c>"conflict"</c>); the existing order is not returned and there is no lookup by
    /// <c>external_id</c>. When a retry after <see cref="WlcmApiException.OutcomeUnknown"/> (or an
    /// <see cref="OperationCanceledException"/>) gets 409, the earlier order exists, but its ID cannot be retrieved and
    /// it cannot be paid through this flow; it is harmless, because it stays unpaid. Create a new order with a new
    /// <c>external_id</c> derived from yours (for example <c>inv-42-r1</c>).
    /// </summary>
    /// <exception cref="ArgumentException">The request is invalid (nothing is sent).</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmOrder> CreateAsync(CreateOrderRequest request, CancellationToken ct = default);

    /// <summary>Returns the order status. Safe to repeat.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmOrderInfo> GetStatusAsync(long orderId, CancellationToken ct = default);

    /// <summary>Cancels an order; returns WLCM's <c>canceled</c> flag.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<bool> CancelAsync(long orderId, CancellationToken ct = default);

    /// <summary>Generates a hosted payment link for an order. Other provider values are not blocked.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmPaymentLink> GenerateLinkAsync(long orderId, WlcmProvider provider, Uri returnUrl, CancellationToken ct = default);

    /// <summary>
    /// Lists the payment providers configured for a partner (labels, icons, percentages). Safe to repeat.
    /// The list can be empty: the sandbox partner gets <c>[]</c> while Click and Payme links and checkout work,
    /// so use it for display, not to decide which providers can take a payment.
    /// </summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmPaymentProviders> GetPaymentProvidersAsync(long partnerId, CancellationToken ct = default);
}
