namespace Wlcm.Checkout;

/// <summary>Hosted checkout: one call creates an order and returns where the payer completes it.</summary>
public interface IWlcmCheckout
{
    /// <summary>
    /// Creates an order and a hosted payment page (or QR content for <c>uzqr</c>). The order it creates is managed with
    /// <c>Orders.GetStatusAsync</c> and <c>Orders.CancelAsync</c>. Card entry happens in the WLCM web view; this
    /// package never takes card data. When the call fails with <see cref="WlcmApiException.OutcomeUnknown"/>, do not
    /// call again with a new <c>external_id</c>: find out through the webhook or the order status first.
    /// </summary>
    /// <exception cref="ArgumentException">The request is invalid (nothing is sent).</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmCheckout> CreateAsync(CreateCheckoutRequest request, CancellationToken ct = default);
}
