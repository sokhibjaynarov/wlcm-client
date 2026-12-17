using System.Text.Json.Serialization;

namespace Wlcm;

/// <summary>The numeric payment state of an order (<c>state</c> in the status response).</summary>
public enum WlcmPaymentState
{
    /// <summary>Cancelled after the payment was taken.</summary>
    CancelledAfterPayment = -2,

    /// <summary>Cancelled before any payment.</summary>
    CancelledBeforePayment = -1,

    /// <summary>Created, not yet started.</summary>
    Created = 0,

    /// <summary>Payment in progress.</summary>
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
