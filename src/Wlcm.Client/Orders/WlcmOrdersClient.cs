using System.Text.Json;

namespace Wlcm.Orders;

internal sealed class WlcmOrdersClient(WlcmTransport transport) : IWlcmOrders
{
    public Task<WlcmOrder> CreateAsync(CreateOrderRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.ReturnUrl);
        ArgumentNullException.ThrowIfNull(request.Description);
        if (string.IsNullOrEmpty(request.ExternalId) || request.ExternalId.Length > 100)
        {
            throw new ArgumentException("ExternalId must be 1 to 100 characters.", nameof(request));
        }

        if (request.Amount.Tiyin <= 0)
        {
            throw new ArgumentException("Amount must be greater than zero.", nameof(request));
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(
            new CreateOrderBody(request.ExternalId, request.Amount, request.ReturnUrl.OriginalString, request.Description),
            WlcmJsonContext.Default.CreateOrderBody);
        return transport.SendAsync(HttpMethod.Post, WlcmPaths.Orders, body, WlcmJsonContext.Default.WlcmOrder, ct);
    }

    public Task<WlcmOrderInfo> GetStatusAsync(long orderId, CancellationToken ct = default)
        => transport.SendAsync(HttpMethod.Get, WlcmPaths.Order(orderId, "status"), null, WlcmJsonContext.Default.WlcmOrderInfo, ct);

    public async Task<bool> CancelAsync(long orderId, CancellationToken ct = default)
    {
        var response = await transport.SendAsync(
            HttpMethod.Post, WlcmPaths.Order(orderId, "cancel"), null, WlcmJsonContext.Default.CancelOrderResponse, ct)
            .ConfigureAwait(false);
        return response.Canceled;
    }

    public Task<WlcmPaymentLink> GenerateLinkAsync(long orderId, WlcmProvider provider, Uri returnUrl, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(returnUrl);
        var body = JsonSerializer.SerializeToUtf8Bytes(
            new GenerateLinkBody(orderId, provider, returnUrl.OriginalString), WlcmJsonContext.Default.GenerateLinkBody);
        return transport.SendAsync(HttpMethod.Post, WlcmPaths.GenerateLink, body, WlcmJsonContext.Default.WlcmPaymentLink, ct);
    }

    public Task<WlcmPaymentProviders> GetPaymentProvidersAsync(long partnerId, CancellationToken ct = default)
        => transport.SendAsync(HttpMethod.Get, WlcmPaths.PaymentProviders(partnerId), null, WlcmJsonContext.Default.WlcmPaymentProviders, ct);
}
