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
    /// <see cref="WlcmApiException.OutcomeUnknown"/> or an <see cref="OperationCanceledException"/>: check
    /// <see cref="GetAsync"/> or the webhook first.
    /// </summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSubscription> ActivateAsync(long subscriptionId, CancellationToken ct = default);

    /// <summary>
    /// Charges the bound card. The answer is a normal result, not an exception, whatever the outcome:
    /// <list type="bullet">
    /// <item><description>success: <see cref="WlcmCharge.Succeeded"/> is <c>true</c>.</description></item>
    /// <item><description>declined: <see cref="WlcmCharge.IsDeclined"/> is <c>true</c>. Retry later with a NEW
    /// <see cref="ChargeRequest.ExternalOrderId"/>.</description></item>
    /// <item><description><c>pending</c> or an unknown status (both flags <c>false</c>): the outcome is not final. Wait
    /// for the subscription webhook or <see cref="GetAsync"/>; never retry with a new ID meanwhile.</description></item>
    /// </list>
    /// Repeating the call with the SAME <see cref="ChargeRequest.ExternalOrderId"/> never re-attempts the charge: WLCM
    /// returns the earlier payment, even a failed one. That makes the same ID the safe retry after
    /// <see cref="WlcmApiException.OutcomeUnknown"/> or an <see cref="OperationCanceledException"/>, both of which
    /// leave the outcome unknown. A new ID is a new charge: use one only after the earlier payment's final status is
    /// known.
    /// </summary>
    /// <exception cref="ArgumentException">The request is invalid (nothing is sent).</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmCharge> ChargeAsync(long subscriptionId, ChargeRequest request, CancellationToken ct = default);

    /// <summary>Cancels a subscription.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSubscription> CancelAsync(long subscriptionId, CancellationToken ct = default);

    /// <summary>Refunds one payment; the subscription itself stays as it is.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="subscriptionPaymentId"/> is not positive (nothing is sent: on WLCM the same call without a
    /// payment cancels the subscription).
    /// </exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSubscription> RefundPaymentAsync(long subscriptionId, long subscriptionPaymentId, CancellationToken ct = default);

    /// <summary>Returns the fiscal receipt of one subscription payment. Safe to repeat.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSubscriptionFiscalReceipt> GetFiscalReceiptAsync(long subscriptionId, long paymentId, CancellationToken ct = default);
}
