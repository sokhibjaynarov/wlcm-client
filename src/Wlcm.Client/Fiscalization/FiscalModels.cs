using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json.Serialization;

namespace Wlcm.Fiscalization;

/// <summary>One line of a fiscal receipt. Prices are sent in tiyin (unconfirmed by WLCM, hence experimental).</summary>
/// <param name="Title">Item name.</param>
/// <param name="Price">Unit price.</param>
/// <param name="Count">Quantity.</param>
/// <param name="Discount">Discount, if any.</param>
/// <param name="Voucher">Voucher amount, if any.</param>
/// <param name="Code">IKPU item classifier code.</param>
/// <param name="PackageCode">Package code.</param>
/// <param name="VatPercent">VAT percent.</param>
/// <param name="Labels">Marking labels.</param>
/// <param name="Pinfl">Seller's PINFL when the receipt needs one. Never printed by <c>ToString()</c>.</param>
/// <param name="Tin">Seller's TIN.</param>
[Experimental("WLCM0001")]
public sealed record WlcmFiscalItem(
    string Title,
    [property: JsonConverter(typeof(TiyinNumberConverter))] UzsAmount Price,
    decimal Count,
    [property: JsonConverter(typeof(TiyinNumberConverter))] UzsAmount? Discount = null,
    [property: JsonConverter(typeof(TiyinNumberConverter))] UzsAmount? Voucher = null,
    string? Code = null,
    string? PackageCode = null,
    int? VatPercent = null,
    IReadOnlyList<string>? Labels = null,
    string? Pinfl = null,
    string? Tin = null)
{
    // The PINFL is personal data: keep it out of logs.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Title = ").Append(Title).Append(", Count = ").Append(Count);
        return true;
    }
}

/// <summary>Which receipt to look up; at least one field is required.</summary>
/// <param name="FiscalId">WLCM fiscal receipt ID.</param>
/// <param name="PaymentId">WLCM payment ID.</param>
/// <param name="ExternalId">Your own order ID.</param>
[Experimental("WLCM0001")]
public sealed record FiscalReceiptQuery(long? FiscalId = null, long? PaymentId = null, string? ExternalId = null);

/// <summary>Input for registering a fiscal receipt.</summary>
/// <param name="Items">Receipt lines; not empty.</param>
/// <param name="PaymentId">WLCM payment ID.</param>
/// <param name="ExternalId">Your own order ID. At least one of <paramref name="PaymentId"/> and this is required.</param>
[Experimental("WLCM0001")]
public sealed record RegisterFiscalReceiptRequest(IReadOnlyList<WlcmFiscalItem> Items, long? PaymentId = null, string? ExternalId = null);

/// <summary>A fiscal receipt.</summary>
/// <param name="Id">Fiscal receipt ID.</param>
/// <param name="PaymentId">Payment ID.</param>
/// <param name="OrderId">Order ID.</param>
/// <param name="FiscalSign">Fiscal sign.</param>
/// <param name="FiscalNumber">Fiscal number.</param>
/// <param name="QrCodeUrl">Receipt QR link.</param>
/// <param name="ReceiptType">Receipt type as WLCM sends it.</param>
/// <param name="IsRefund">Whether this is a refund receipt.</param>
/// <param name="PrintedAt">Print time.</param>
[Experimental("WLCM0001")]
public sealed record WlcmFiscalReceipt(
    long Id,
    long PaymentId,
    long OrderId,
    [property: JsonRequired] string FiscalSign,
    [property: JsonRequired] string FiscalNumber,
    Uri? QrCodeUrl,
    string? ReceiptType,
    bool IsRefund,
    DateTimeOffset? PrintedAt);

/// <summary>The result of registering a fiscal receipt.</summary>
/// <param name="Message">Message from WLCM, if any.</param>
/// <param name="FiscalId">Fiscal receipt ID.</param>
/// <param name="FiscalNumber">Fiscal number.</param>
/// <param name="FiscalSign">Fiscal sign.</param>
/// <param name="QrCodeUrl">Receipt QR link.</param>
/// <param name="IsRefund">Whether this is a refund receipt.</param>
/// <param name="PrintedAt">Print time.</param>
[Experimental("WLCM0001")]
public sealed record WlcmFiscalRegistration(
    string? Message,
    long FiscalId,
    [property: JsonRequired] string FiscalNumber,
    [property: JsonRequired] string FiscalSign,
    Uri? QrCodeUrl,
    bool IsRefund,
    DateTimeOffset? PrintedAt);

[Experimental("WLCM0001")]
internal sealed record RegisterFiscalBody(IReadOnlyList<WlcmFiscalItem> Items, long? PaymentId, string? ExternalId);

[Experimental("WLCM0001")]
internal static class WlcmFiscalItems
{
    /// <summary>True when every line exists and has a title: a receipt line without one is never sent.</summary>
    public static bool AreComplete(IReadOnlyList<WlcmFiscalItem> items)
    {
        foreach (var item in items)
        {
            if (item is null || string.IsNullOrEmpty(item.Title))
            {
                return false;
            }
        }

        return true;
    }
}
