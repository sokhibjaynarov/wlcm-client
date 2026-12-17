using System.Globalization;
using System.Text.Json;

namespace Wlcm.Fiscalization;

#pragma warning disable WLCM0001 // The implementation is part of the experimental surface.
internal sealed class WlcmFiscalizationClient(WlcmTransport transport) : IWlcmFiscalization
{
    public Task<WlcmFiscalReceipt> GetAsync(FiscalReceiptQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string>(3);
        if (query.FiscalId is { } fiscalId)
        {
            parts.Add("fiscal_id=" + fiscalId.ToString(CultureInfo.InvariantCulture));
        }

        if (query.PaymentId is { } paymentId)
        {
            parts.Add("payment_id=" + paymentId.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrEmpty(query.ExternalId))
        {
            parts.Add("external_id=" + Uri.EscapeDataString(query.ExternalId));
        }

        if (parts.Count == 0)
        {
            throw new ArgumentException("Set at least one of FiscalId, PaymentId and ExternalId.", nameof(query));
        }

        return transport.SendAsync(
            HttpMethod.Get, WlcmPaths.Fiscalization + "?" + string.Join('&', parts), null, WlcmJsonContext.Default.WlcmFiscalReceipt, ct);
    }

    public Task<WlcmFiscalRegistration> RegisterAsync(RegisterFiscalReceiptRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Items is null || request.Items.Count == 0)
        {
            throw new ArgumentException("Items must contain at least one item.", nameof(request));
        }

        if (!WlcmFiscalItems.AreComplete(request.Items))
        {
            throw new ArgumentException("Every item needs a title.", nameof(request));
        }

        if (request.PaymentId is null && string.IsNullOrEmpty(request.ExternalId))
        {
            throw new ArgumentException("Set PaymentId or ExternalId.", nameof(request));
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(
            new RegisterFiscalBody(request.Items, request.PaymentId, request.ExternalId), WlcmJsonContext.Default.RegisterFiscalBody);
        return transport.SendAsync(
            HttpMethod.Post, WlcmPaths.FiscalizationRegister, body, WlcmJsonContext.Default.WlcmFiscalRegistration, ct);
    }
}
