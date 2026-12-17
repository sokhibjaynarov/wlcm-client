using System.Diagnostics.CodeAnalysis;

namespace Wlcm;

/// <summary>A verified incoming WLCM webhook event.</summary>
/// <param name="Timestamp">The event time in Unix milliseconds (signed).</param>
public abstract record WlcmWebhookEvent(long Timestamp)
{
    /// <summary>The event time.</summary>
    public DateTimeOffset OccurredAt => DateTimeOffset.FromUnixTimeMilliseconds(Timestamp);
}

/// <summary>A payment event: WLCM sends it when an order's payment state changes.</summary>
/// <remarks>
/// Only <c>order_id</c>, <c>payment_id</c>, <c>state</c> and <c>timestamp</c> are signed. <see cref="Amount"/>,
/// <see cref="ExternalId"/> and <see cref="Provider"/> are not: before acting on them, compare them with your
/// own order record (or fetch the order status) instead of trusting the webhook.
/// </remarks>
/// <param name="ExternalId">Your order reference (not signed); <see langword="null"/> when it is missing or unreadable.</param>
/// <param name="OrderId">The WLCM order id.</param>
/// <param name="PaymentId">The WLCM payment id.</param>
/// <param name="Amount">The amount, read from a so'm string or number (not signed); <see langword="null"/> when it is missing or unreadable.</param>
/// <param name="State">The payment state.</param>
/// <param name="Provider">The payment provider, when WLCM sends a readable one (not signed).</param>
/// <param name="Timestamp">The event time in Unix milliseconds.</param>
public sealed record WlcmPaymentEvent(
    string? ExternalId,
    long OrderId,
    long PaymentId,
    UzsAmount? Amount,
    WlcmPaymentState State,
    WlcmProvider? Provider,
    long Timestamp) : WlcmWebhookEvent(Timestamp)
{
    /// <summary>True when <see cref="State"/> is <see cref="WlcmPaymentState.Success"/>.</summary>
    public bool IsSuccess => State == WlcmPaymentState.Success;
}

/// <summary>A subscription event (<c>subscription.activated</c>, <c>.charged</c>, ...).</summary>
/// <remarks>
/// Only <see cref="ExternalOrderId"/>, <see cref="Event"/> and <see cref="WlcmWebhookEvent.Timestamp"/> are
/// signed; every other field can be changed by whoever relays the request. An unsigned field that is missing or
/// unreadable is <see langword="null"/>.
/// </remarks>
/// <param name="Event">The event type (signed).</param>
/// <param name="ExternalOrderId">Your order reference (signed; a numeric value is kept as its JSON text).</param>
/// <param name="ExternalUserId">Your user reference (not signed).</param>
/// <param name="SubscriptionId">The WLCM subscription id (not signed).</param>
/// <param name="PaymentId">The payment id, when the event has one (not signed).</param>
/// <param name="CardId">The card reference (not signed).</param>
/// <param name="Amount">The amount, read as so'm; the unit is not confirmed (not signed).</param>
/// <param name="Status">The status text (not signed).</param>
/// <param name="Timestamp">The event time in Unix milliseconds.</param>
public sealed record WlcmSubscriptionEvent(
    WlcmSubscriptionEventType Event,
    string ExternalOrderId,
    string? ExternalUserId,
    long? SubscriptionId,
    long? PaymentId,
    string? CardId,
    [property: Experimental("WLCM0001")] UzsAmount? Amount,
    string? Status,
    long Timestamp) : WlcmWebhookEvent(Timestamp);
