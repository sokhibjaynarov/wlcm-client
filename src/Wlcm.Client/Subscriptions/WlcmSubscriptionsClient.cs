using System.Globalization;
using System.Text.Json;

namespace Wlcm.Subscriptions;

internal sealed class WlcmSubscriptionsClient(WlcmTransport transport) : IWlcmSubscriptions
{
    public Task<WlcmSubscription> CreateAsync(CreateSubscriptionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateId(request.ExternalOrderId, nameof(request.ExternalOrderId));
        ValidateId(request.ExternalUserId, nameof(request.ExternalUserId));
        ValidateAmount(request.Amount);

        var body = JsonSerializer.SerializeToUtf8Bytes(
            new CreateSubscriptionBody(request.ExternalOrderId, request.ExternalUserId, request.Amount, request.ReturnUrl?.OriginalString),
            WlcmJsonContext.Default.CreateSubscriptionBody);
        return transport.SendAsync(HttpMethod.Post, WlcmPaths.Subscriptions, body, WlcmJsonContext.Default.WlcmSubscription, ct);
    }

    public Task<WlcmSubscription> GetAsync(long subscriptionId, CancellationToken ct = default)
        => transport.SendAsync(HttpMethod.Get, WlcmPaths.Subscription(subscriptionId), null, WlcmJsonContext.Default.WlcmSubscription, ct);

    public Task<WlcmSubscription> ActivateAsync(long subscriptionId, CancellationToken ct = default)
        => transport.SendAsync(HttpMethod.Post, WlcmPaths.Subscription(subscriptionId, "activate"), null, WlcmJsonContext.Default.WlcmSubscription, ct);

    public Task<WlcmCharge> ChargeAsync(long subscriptionId, ChargeRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateId(request.CardId, nameof(request.CardId));
        ValidateId(request.ExternalOrderId, nameof(request.ExternalOrderId));
        ValidateAmount(request.Amount);

        var body = JsonSerializer.SerializeToUtf8Bytes(
            new ChargeBody(request.Amount, request.CardId, request.ExternalOrderId), WlcmJsonContext.Default.ChargeBody);
        return transport.SendAsync(HttpMethod.Post, WlcmPaths.Subscription(subscriptionId, "charge"), body, WlcmJsonContext.Default.WlcmCharge, ct);
    }

    public Task<WlcmSubscription> CancelAsync(long subscriptionId, CancellationToken ct = default)
        => transport.SendAsync(HttpMethod.Post, WlcmPaths.Subscription(subscriptionId, "cancel"), null, WlcmJsonContext.Default.WlcmSubscription, ct);

    public Task<WlcmSubscription> RefundPaymentAsync(long subscriptionId, long subscriptionPaymentId, CancellationToken ct = default)
    {
        // Without the payment id the same path cancels the whole subscription: never send a refund that names no payment.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(subscriptionPaymentId);
        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"{WlcmPaths.Subscription(subscriptionId, "cancel")}?subscription_payment_id={subscriptionPaymentId}");
        return transport.SendAsync(HttpMethod.Post, path, null, WlcmJsonContext.Default.WlcmSubscription, ct);
    }

    public Task<WlcmSubscriptionFiscalReceipt> GetFiscalReceiptAsync(long subscriptionId, long paymentId, CancellationToken ct = default)
    {
        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"{WlcmPaths.Subscription(subscriptionId, "fiscal")}?payment_id={paymentId}");
        return transport.SendAsync(HttpMethod.Get, path, null, WlcmJsonContext.Default.WlcmSubscriptionFiscalReceipt, ct);
    }

    private static void ValidateId(string? value, string name)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 100)
        {
            throw new ArgumentException($"{name} must be 1 to 100 characters.", "request");
        }
    }

    private static void ValidateAmount(UzsAmount amount)
    {
        if (amount.Tiyin <= 0)
        {
            throw new ArgumentException("Amount must be greater than zero.", "request");
        }

        if (!amount.IsWholeSom)
        {
            throw new ArgumentException("Amount must be a whole number of so'm (WLCM rounds fractions up).", "request");
        }
    }
}
