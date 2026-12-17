using System.Text.Json;

namespace Wlcm.Checkout;

internal sealed class WlcmCheckoutClient(WlcmTransport transport) : IWlcmCheckout
{
    public Task<WlcmCheckout> CreateAsync(CreateCheckoutRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.ReturnUrl);
        if (request.ExternalId is { Length: > 100 })
        {
            throw new ArgumentException("ExternalId must be at most 100 characters.", nameof(request));
        }

        if (request.Amount.Tiyin <= 0)
        {
            throw new ArgumentException("Amount must be greater than zero.", nameof(request));
        }

        // The value that is validated is the value that is sent.
        var provider = request.Provider.Value?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(provider))
        {
            throw new ArgumentException("Provider is required.", nameof(request));
        }

        if (provider == "card")
        {
            throw new ArgumentException("The card provider is not supported: card entry happens in the WLCM web view.", nameof(request));
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(
            new CheckoutBody(request.ExternalId, request.Amount, new WlcmProvider(provider), request.ReturnUrl.OriginalString),
            WlcmJsonContext.Default.CheckoutBody);
        return transport.SendAsync(HttpMethod.Post, WlcmPaths.Checkout, body, WlcmJsonContext.Default.WlcmCheckout, ct);
    }
}
