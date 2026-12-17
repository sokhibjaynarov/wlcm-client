using System.Text.Json.Serialization;

namespace Wlcm.Orders;

/// <summary>Input for creating an order.</summary>
/// <param name="ExternalId">Your own order ID, 1 to 100 characters, unique within the partner.</param>
/// <param name="Amount">Amount to pay; must be greater than zero.</param>
/// <param name="ReturnUrl">Where the payer returns after paying.</param>
/// <param name="Description">Order description.</param>
public sealed record CreateOrderRequest(string ExternalId, UzsAmount Amount, Uri ReturnUrl, string Description);

/// <summary>A created order.</summary>
/// <param name="OrderId">WLCM order ID.</param>
/// <param name="OrderUuid">WLCM order UUID.</param>
/// <param name="ExternalId">Your order ID.</param>
/// <param name="Amount">Amount (tiyin on the wire).</param>
/// <param name="Status">
/// Status. WLCM's documentation shows no status in this answer, while the sandbox returns <c>"created"</c>:
/// <see langword="null"/> when it is absent. Read the state of an order from <see cref="IWlcmOrders.GetStatusAsync"/>.
/// </param>
public sealed record WlcmOrder(
    [property: JsonRequired] long OrderId,
    Guid OrderUuid,
    [property: JsonRequired] string ExternalId,
    [property: JsonConverter(typeof(TiyinNumberConverter))] UzsAmount Amount,
    WlcmOrderStatus? Status);

/// <summary>The status of an order.</summary>
/// <param name="OrderId">WLCM order ID.</param>
/// <param name="ExternalOrderId">Your order ID.</param>
/// <param name="PaymentId">Payment ID once a payment exists.</param>
/// <param name="Amount">Amount (so'm number on the wire).</param>
/// <param name="Status">Status string.</param>
/// <param name="State">Numeric payment state.</param>
/// <param name="Gateway">Provider that took the payment.</param>
/// <param name="TransactionId">Provider transaction ID.</param>
/// <param name="IsPaid">Paid.</param>
/// <param name="IsPending">Pending.</param>
/// <param name="IsCancelled">Cancelled.</param>
/// <param name="IsCompleted">Completed.</param>
/// <param name="ErrorCode">Error code, if any.</param>
/// <param name="ErrorMessage">Error message, if any.</param>
/// <param name="CreatedAt">Creation time (null while pending).</param>
/// <param name="UpdatedAt">Last update (null while pending).</param>
/// <param name="PerformedAt">Payment time (null while pending).</param>
/// <param name="FiscalUrl">Fiscal receipt URL, if any.</param>
public sealed record WlcmOrderInfo(
    [property: JsonRequired] long OrderId,
    string? ExternalOrderId,
    long? PaymentId,
    [property: JsonRequired, JsonConverter(typeof(SomNumberConverter))] UzsAmount Amount,
    [property: JsonRequired] WlcmOrderStatus Status,
    [property: JsonRequired] WlcmPaymentState State,
    string? Gateway,
    string? TransactionId,
    [property: JsonRequired] bool IsPaid,
    bool IsPending,
    bool IsCancelled,
    bool IsCompleted,
    string? ErrorCode,
    string? ErrorMessage,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? PerformedAt,
    string? FiscalUrl);

/// <summary>A hosted payment link.</summary>
/// <param name="OrderId">WLCM order ID.</param>
/// <param name="ExternalId">Your order ID.</param>
/// <param name="CheckoutUrl">URL to send the payer to.</param>
public sealed record WlcmPaymentLink([property: JsonRequired] long OrderId, string? ExternalId, [property: JsonRequired] Uri CheckoutUrl);

/// <summary>The payment providers configured for a partner.</summary>
/// <param name="PartnerId">Partner ID.</param>
/// <param name="UsePercent">Whether provider percentages apply.</param>
/// <param name="Providers">The providers; can be empty.</param>
public sealed record WlcmPaymentProviders(long PartnerId, bool UsePercent, [property: JsonRequired] IReadOnlyList<WlcmPaymentProviderInfo> Providers);

/// <summary>One payment provider.</summary>
/// <param name="Name">Provider code.</param>
/// <param name="Label">Display label, if any.</param>
/// <param name="Icon">Icon, if any.</param>
/// <param name="Hint">Hint text, if any.</param>
/// <param name="Percent">Commission percent.</param>
/// <param name="SortOrder">Display order.</param>
public sealed record WlcmPaymentProviderInfo([property: JsonRequired] WlcmProvider Name, string? Label, string? Icon, string? Hint, decimal Percent, int SortOrder);

internal sealed record CreateOrderBody(
    string ExternalId,
    [property: JsonConverter(typeof(TiyinNumberConverter))] UzsAmount Amount,
    string ReturnUrl,
    string Description);

internal sealed record GenerateLinkBody(long OrderId, WlcmProvider PaymentProvider, string ReturnUrl);

internal sealed record CancelOrderResponse(long OrderId, [property: JsonRequired] bool Canceled);
