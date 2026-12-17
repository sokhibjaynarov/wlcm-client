using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wlcm.Subscriptions;

/// <summary>Input for creating a subscription.</summary>
/// <param name="ExternalOrderId">Your own ID, 1 to 100 characters.</param>
/// <param name="ExternalUserId">Your payer ID, 1 to 100 characters.</param>
/// <param name="Amount">Subscription amount; whole so'm, greater than zero.</param>
/// <param name="ReturnUrl">Where the payer returns after the web view.</param>
public sealed record CreateSubscriptionRequest(string ExternalOrderId, string ExternalUserId, UzsAmount Amount, Uri? ReturnUrl = null);

/// <summary>Input for charging a subscription's card.</summary>
/// <param name="Amount">Amount; whole so'm, greater than zero.</param>
/// <param name="CardId">The card ID bound in WLCM's web view (the subscription webhook's <c>card_id</c> field).</param>
/// <param name="ExternalOrderId">
/// Your own charge ID, 1 to 100 characters. Reusing it never charges again: WLCM returns the earlier payment, even a
/// failed one. A new attempt after a declined charge needs a new ID.
/// </param>
public sealed record ChargeRequest(UzsAmount Amount, string CardId, string ExternalOrderId)
{
    // The card reference stays out of logs and exception texts.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Amount = ").Append(Amount).Append(", ExternalOrderId = ").Append(ExternalOrderId);
        return true;
    }
}

/// <summary>A subscription.</summary>
/// <param name="Id">WLCM subscription ID.</param>
/// <param name="PartnerId">Partner ID.</param>
/// <param name="ExternalOrderId">Your ID.</param>
/// <param name="ExternalUserId">Your payer ID.</param>
/// <param name="Amount">Amount (so'm on the wire).</param>
/// <param name="Status">Status.</param>
/// <param name="CreatedAt">Creation time.</param>
public sealed record WlcmSubscription(
    [property: JsonRequired] long Id,
    long PartnerId,
    [property: JsonRequired] string ExternalOrderId,
    [property: JsonRequired] string ExternalUserId,
    [property: JsonConverter(typeof(SomNumberConverter))] UzsAmount Amount,
    [property: JsonRequired] WlcmSubscriptionStatus Status,
    DateTimeOffset? CreatedAt)
{
    /// <summary>Fields the package does not model (<c>last_payment_id</c>, <c>last_payment_status</c>, <c>transaction_id</c> and undocumented ones).</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }
}

/// <summary>
/// The result of a charge. A 2xx answer is not always a success; read the outcome from the status:
/// <list type="bullet">
/// <item><description><see cref="Succeeded"/>: the money was taken.</description></item>
/// <item><description><see cref="IsDeclined"/>: the charge failed (for example <c>insufficient_funds</c>). Retry later
/// with a NEW <see cref="ChargeRequest.ExternalOrderId"/>; the same ID returns this failed payment again.</description></item>
/// <item><description>Neither (<c>pending</c> or a status the package does not know): the outcome is not final. Wait for
/// the subscription webhook or poll <see cref="IWlcmSubscriptions.GetAsync"/>; never retry with a new ID until the final
/// status is known, or the card may be charged twice.</description></item>
/// </list>
/// </summary>
/// <param name="SubscriptionId">Subscription ID.</param>
/// <param name="PaymentId">Subscription payment ID.</param>
/// <param name="Amount">Amount (so'm on the wire).</param>
/// <param name="Status">Payment status.</param>
/// <param name="ErrorCode">Error code when the charge failed.</param>
/// <param name="ErrorMessage">Error message when the charge failed.</param>
public sealed record WlcmCharge(
    long SubscriptionId,
    long PaymentId,
    [property: JsonConverter(typeof(SomNumberConverter))] UzsAmount Amount,
    [property: JsonRequired] WlcmSubscriptionPaymentStatus Status,
    string? ErrorCode,
    string? ErrorMessage)
{
    /// <summary>True only when the payment status is <c>success</c>.</summary>
    [JsonIgnore]
    public bool Succeeded => Status == WlcmSubscriptionPaymentStatus.Success;

    /// <summary>
    /// True only when the payment status is <c>failed</c>: the charge was declined and is final. A new attempt needs a
    /// new <see cref="ChargeRequest.ExternalOrderId"/>. When both this and <see cref="Succeeded"/> are false the outcome
    /// is not final yet.
    /// </summary>
    [JsonIgnore]
    public bool IsDeclined => Status == WlcmSubscriptionPaymentStatus.Failed;
}

/// <summary>The fiscal receipt of a subscription payment.</summary>
/// <param name="SubscriptionId">Subscription ID.</param>
/// <param name="SubscriptionPaymentId">Subscription payment ID.</param>
/// <param name="FiscalNumber">Fiscal number.</param>
/// <param name="FiscalSign">Fiscal sign.</param>
/// <param name="QrCodeUrl">Receipt QR link.</param>
/// <param name="IsRefund">Whether this is a refund receipt.</param>
/// <param name="PrintedAt">Print time.</param>
public sealed record WlcmSubscriptionFiscalReceipt(
    long SubscriptionId,
    long SubscriptionPaymentId,
    [property: JsonRequired] string FiscalNumber,
    [property: JsonRequired] string FiscalSign,
    Uri? QrCodeUrl,
    bool IsRefund,
    DateTimeOffset? PrintedAt);

internal sealed record CreateSubscriptionBody(
    string ExternalOrderId,
    string ExternalUserId,
    [property: JsonConverter(typeof(SomNumberConverter))] UzsAmount Amount,
    string? ReturnUrl);

internal sealed record ChargeBody(
    [property: JsonConverter(typeof(SomNumberConverter))] UzsAmount Amount,
    string CardId,
    string ExternalOrderId)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Amount = ").Append(Amount).Append(", ExternalOrderId = ").Append(ExternalOrderId);
        return true;
    }
}
