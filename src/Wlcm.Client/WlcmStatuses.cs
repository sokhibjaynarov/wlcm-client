using System.Text.Json.Serialization;

namespace Wlcm;

/// <summary>The numeric payment state of an order (<c>state</c> in the status response and in a payment webhook).</summary>
/// <remarks>
/// The status response uses all five values. A payment webhook uses three: WLCM sends <c>1</c> for both
/// <see cref="Created"/> and <see cref="Pending"/>, and <c>-2</c> for both cancellations.
/// </remarks>
public enum WlcmPaymentState
{
    /// <summary>
    /// Cancelled after the payment was taken. In a payment webhook <c>-2</c> also stands for
    /// <see cref="CancelledBeforePayment"/>.
    /// </summary>
    CancelledAfterPayment = -2,

    /// <summary>Cancelled before any payment.</summary>
    CancelledBeforePayment = -1,

    /// <summary>Created, not yet started.</summary>
    Created = 0,

    /// <summary>Payment in progress. In a payment webhook <c>1</c> also stands for <see cref="Created"/>.</summary>
    Pending = 1,

    /// <summary>Paid.</summary>
    Success = 2,
}

/// <summary>The order status string. Open set: unknown values still deserialize.</summary>
/// <param name="Value">The status as WLCM sends it.</param>
[JsonConverter(typeof(WlcmStringValueConverter<WlcmOrderStatus>))]
public readonly record struct WlcmOrderStatus(string Value) : IWlcmStringValue<WlcmOrderStatus>
{
    /// <summary><c>"created"</c>: returned by the sandbox create call (not in WLCM's documented list).</summary>
    public static WlcmOrderStatus Created { get; } = new("created");

    /// <summary><c>"pending"</c>.</summary>
    public static WlcmOrderStatus Pending { get; } = new("pending");

    /// <summary><c>"paid"</c>.</summary>
    public static WlcmOrderStatus Paid { get; } = new("paid");

    /// <summary><c>"cancelled"</c>.</summary>
    public static WlcmOrderStatus Cancelled { get; } = new("cancelled");

    static WlcmOrderStatus IWlcmStringValue<WlcmOrderStatus>.From(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>The subscription status string. Open set: unknown values still deserialize.</summary>
/// <param name="Value">The status as WLCM sends it.</param>
[JsonConverter(typeof(WlcmStringValueConverter<WlcmSubscriptionStatus>))]
public readonly record struct WlcmSubscriptionStatus(string Value) : IWlcmStringValue<WlcmSubscriptionStatus>
{
    /// <summary><c>"pending"</c>.</summary>
    public static WlcmSubscriptionStatus Pending { get; } = new("pending");

    /// <summary><c>"card_attached"</c>.</summary>
    public static WlcmSubscriptionStatus CardAttached { get; } = new("card_attached");

    /// <summary><c>"active"</c>.</summary>
    public static WlcmSubscriptionStatus Active { get; } = new("active");

    /// <summary><c>"cancelled"</c>.</summary>
    public static WlcmSubscriptionStatus Cancelled { get; } = new("cancelled");

    /// <summary><c>"expired"</c>.</summary>
    public static WlcmSubscriptionStatus Expired { get; } = new("expired");

    static WlcmSubscriptionStatus IWlcmStringValue<WlcmSubscriptionStatus>.From(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>The status of one subscription payment. Open set: unknown values still deserialize.</summary>
/// <param name="Value">The status as WLCM sends it.</param>
[JsonConverter(typeof(WlcmStringValueConverter<WlcmSubscriptionPaymentStatus>))]
public readonly record struct WlcmSubscriptionPaymentStatus(string Value) : IWlcmStringValue<WlcmSubscriptionPaymentStatus>
{
    /// <summary><c>"pending"</c>.</summary>
    public static WlcmSubscriptionPaymentStatus Pending { get; } = new("pending");

    /// <summary><c>"success"</c>.</summary>
    public static WlcmSubscriptionPaymentStatus Success { get; } = new("success");

    /// <summary><c>"failed"</c>.</summary>
    public static WlcmSubscriptionPaymentStatus Failed { get; } = new("failed");

    /// <summary><c>"refunded"</c>.</summary>
    public static WlcmSubscriptionPaymentStatus Refunded { get; } = new("refunded");

    static WlcmSubscriptionPaymentStatus IWlcmStringValue<WlcmSubscriptionPaymentStatus>.From(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>The type of a subscription webhook event. Open set: unknown values still parse.</summary>
/// <param name="Value">The event name as WLCM sends it.</param>
public readonly record struct WlcmSubscriptionEventType(string Value)
{
    /// <summary><c>"subscription.activated"</c>.</summary>
    public static WlcmSubscriptionEventType Activated { get; } = new("subscription.activated");

    /// <summary><c>"subscription.charged"</c>.</summary>
    public static WlcmSubscriptionEventType Charged { get; } = new("subscription.charged");

    /// <summary><c>"subscription.charge_failed"</c>.</summary>
    public static WlcmSubscriptionEventType ChargeFailed { get; } = new("subscription.charge_failed");

    /// <summary><c>"subscription.refunded"</c>.</summary>
    public static WlcmSubscriptionEventType Refunded { get; } = new("subscription.refunded");

    /// <summary><c>"subscription.cancelled"</c>.</summary>
    public static WlcmSubscriptionEventType Cancelled { get; } = new("subscription.cancelled");

    /// <inheritdoc />
    public override string ToString() => Value;
}
