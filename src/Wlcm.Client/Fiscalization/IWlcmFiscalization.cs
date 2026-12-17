using System.Diagnostics.CodeAnalysis;

namespace Wlcm.Fiscalization;

/// <summary>
/// Fiscal receipts. Experimental: WLCM has not confirmed the money units (item amounts are sent in tiyin).
/// </summary>
[Experimental("WLCM0001")]
public interface IWlcmFiscalization
{
    /// <summary>Returns a fiscal receipt. Safe to repeat.</summary>
    /// <exception cref="ArgumentException">The query has no field set (nothing is sent).</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmFiscalReceipt> GetAsync(FiscalReceiptQuery query, CancellationToken ct = default);

    /// <summary>
    /// Registers a fiscal receipt. Do not repeat after <see cref="WlcmApiException.OutcomeUnknown"/>: look the receipt up first.
    /// </summary>
    /// <exception cref="ArgumentException">The request is invalid (nothing is sent).</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmFiscalRegistration> RegisterAsync(RegisterFiscalReceiptRequest request, CancellationToken ct = default);
}
