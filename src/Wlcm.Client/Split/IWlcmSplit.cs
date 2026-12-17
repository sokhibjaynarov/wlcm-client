using System.Diagnostics.CodeAnalysis;

namespace Wlcm.Split;

/// <summary>Splitting a payment between recipients. Experimental: WLCM has not confirmed the money units.</summary>
[Experimental("WLCM0001")]
public interface IWlcmSplit
{
    /// <summary>
    /// Splits a payment. Recipients are all fixed or all percent, no (type, ID) repeats, and percents sum to exactly 100.
    /// Do not repeat after <see cref="WlcmApiException.OutcomeUnknown"/>: read the split first.
    /// </summary>
    /// <exception cref="ArgumentException">The recipients are invalid (nothing is sent).</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSplitResult> CreateAsync(long paymentId, IReadOnlyList<WlcmSplitRecipient> recipients, CancellationToken ct = default);

    /// <summary>Returns a payment's split. Safe to repeat.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmSplitResult> GetAsync(long paymentId, CancellationToken ct = default);
}
