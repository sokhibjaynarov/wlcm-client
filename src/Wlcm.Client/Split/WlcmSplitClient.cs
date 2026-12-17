using System.Text.Json;
using Wlcm.Fiscalization;

namespace Wlcm.Split;

#pragma warning disable WLCM0001 // The implementation is part of the experimental surface.
internal sealed class WlcmSplitClient(WlcmTransport transport) : IWlcmSplit
{
    public Task<WlcmSplitResult> CreateAsync(long paymentId, IReadOnlyList<WlcmSplitRecipient> recipients, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        if (recipients.Count == 0 || recipients.Any(r => r is null))
        {
            throw new ArgumentException("At least one recipient is required.", nameof(recipients));
        }

        if (recipients.Any(r => r.Items is { } items && !WlcmFiscalItems.AreComplete(items)))
        {
            throw new ArgumentException("Every fiscal item needs a title.", nameof(recipients));
        }

        var isPercent = recipients[0].PercentShare is not null;
        if (recipients.Any(r => (r.PercentShare is not null) != isPercent))
        {
            throw new ArgumentException("All recipients must be fixed or all percent.", nameof(recipients));
        }

        if (recipients.Select(r => (r.Type, r.RecipientId)).Distinct().Count() != recipients.Count)
        {
            throw new ArgumentException("A recipient (type, ID) appears twice.", nameof(recipients));
        }

        if (isPercent)
        {
            if (recipients.Any(r => r.PercentShare is not > 0 or > 100))
            {
                throw new ArgumentException("Each percent must be greater than 0 and at most 100.", nameof(recipients));
            }

            if (recipients.Sum(r => r.PercentShare!.Value) != 100m)
            {
                throw new ArgumentException("Percents must add up to exactly 100.", nameof(recipients));
            }
        }

        var bodies = recipients
            .Select(r => new SplitRecipientBody(
                r.RecipientId, r.Type, isPercent ? "percent" : "fixed", Normalize(isPercent ? r.PercentShare!.Value : r.Amount!.Value.Som), r.Description, r.Items, r.SendOfd))
            .ToList();
        var body = JsonSerializer.SerializeToUtf8Bytes(new SplitBody(bodies), WlcmJsonContext.Default.SplitBody);
        return transport.SendAsync(HttpMethod.Post, WlcmPaths.Split(paymentId), body, WlcmJsonContext.Default.WlcmSplitResult, ct);
    }

    public Task<WlcmSplitResult> GetAsync(long paymentId, CancellationToken ct = default)
        => transport.SendAsync(HttpMethod.Get, WlcmPaths.Split(paymentId), null, WlcmJsonContext.Default.WlcmSplitResult, ct);

    // WLCM carries the percentage (percent split) or so'm (fixed split) in `amount`; drop trailing zeros: 60.00 -> 60.
    private static decimal Normalize(decimal value) => value / 1.000000000000000000000000000000m;
}
