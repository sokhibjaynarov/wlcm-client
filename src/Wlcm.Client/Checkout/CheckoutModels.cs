using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wlcm.Checkout;

/// <summary>Input for a hosted checkout.</summary>
/// <param name="Amount">Amount to pay; must be greater than zero.</param>
/// <param name="ReturnUrl">Where the payer returns after paying.</param>
/// <param name="Provider">Payment provider. Required; an empty value or <c>card</c> is refused. Sent trimmed and lower-cased.</param>
/// <param name="ExternalId">Your own order ID, at most 100 characters (optional).</param>
public sealed record CreateCheckoutRequest(UzsAmount Amount, Uri ReturnUrl, WlcmProvider Provider, string? ExternalId = null);

/// <summary>A created checkout.</summary>
/// <param name="OrderId">WLCM order ID.</param>
/// <param name="ExternalId">Your order ID, if you sent one.</param>
/// <param name="State">Numeric payment state.</param>
/// <param name="CheckoutUrl">Hosted payment page, for redirect providers.</param>
/// <param name="QrContent">QR content, for <c>uzqr</c>.</param>
/// <param name="Message">Message from WLCM, if any.</param>
public sealed record WlcmCheckout(
    [property: JsonRequired] long OrderId,
    string? ExternalId,
    WlcmPaymentState State,
    Uri? CheckoutUrl,
    string? QrContent,
    string? Message)
{
    /// <summary>
    /// Fields the package does not model (<c>payment_session</c>, <c>transaction_id</c>, <c>otp_sent_phone</c>,
    /// <c>cid</c> and undocumented ones).
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }

    // The extra fields can hold a payer's phone number: keep them out of logs.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("OrderId = ").Append(OrderId).Append(", State = ").Append(State);
        return true;
    }
}

internal sealed record CheckoutBody(
    string? ExternalId,
    [property: JsonConverter(typeof(TiyinNumberConverter))] UzsAmount Amount,
    WlcmProvider PaymentProvider,
    string ReturnUrl);
