namespace Wlcm.Subscriptions;

/// <summary>
/// Recurring card charges that the partner schedules itself (WLCM has no interval). The package never takes card
/// data: the card is bound in WLCM's web view and its ID reaches the partner in the subscription webhook's
/// <c>card_id</c> field.
/// </summary>
public interface IWlcmSubscriptions
{
    /// <summary>Creates a subscription. No money is taken.</summary>
    /// <exception cref="ArgumentException">The request is invalid (nothing is sent).</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSubscription> CreateAsync(CreateSubscriptionRequest request, CancellationToken ct = default);

    /// <summary>Returns a subscription. Safe to repeat.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSubscription> GetAsync(long subscriptionId, CancellationToken ct = default);

    /// <summary>
    /// Activates a subscription and takes the first payment. Do not call it again after
    /// <see cref="WlcmApiException.OutcomeUnknown"/>: check <see cref="GetAsync"/> or the webhook first.
    /// </summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSubscription> ActivateAsync(long subscriptionId, CancellationToken ct = default);

    /// <summary>
    /// Charges the bound card. Repeating the call with the SAME <see cref="ChargeRequest.ExternalOrderId"/> is safe;
    /// a new ID charges the card a second time. A declined charge is a normal result
    /// (<see cref="WlcmCharge.Succeeded"/> is <c>false</c>), not an exception.
    /// </summary>
    /// <exception cref="ArgumentException">The request is invalid (nothing is sent).</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmCharge> ChargeAsync(long subscriptionId, ChargeRequest request, CancellationToken ct = default);

    /// <summary>Cancels a subscription.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSubscription> CancelAsync(long subscriptionId, CancellationToken ct = default);

    /// <summary>Refunds one payment; the subscription itself stays as it is.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSubscription> RefundPaymentAsync(long subscriptionId, long subscriptionPaymentId, CancellationToken ct = default);

    /// <summary>Returns the fiscal receipt of one subscription payment. Safe to repeat.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSubscriptionFiscalReceipt> GetFiscalReceiptAsync(long subscriptionId, long paymentId, CancellationToken ct = default);
}
