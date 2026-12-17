using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Wlcm.Fiscalization;

namespace Wlcm.Split;

/// <summary>Who receives a share of a split payment. Open set.</summary>
/// <param name="Value">The type as WLCM sends it.</param>
[Experimental("WLCM0001")]
[JsonConverter(typeof(WlcmStringValueConverter<WlcmSplitRecipientType>))]
public readonly record struct WlcmSplitRecipientType(string Value) : IWlcmStringValue<WlcmSplitRecipientType>
{
    /// <summary><c>"brand"</c>.</summary>
    public static WlcmSplitRecipientType Brand { get; } = new("brand");

    /// <summary><c>"partner"</c>.</summary>
    public static WlcmSplitRecipientType Partner { get; } = new("partner");

    static WlcmSplitRecipientType IWlcmStringValue<WlcmSplitRecipientType>.From(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>One recipient of a split. Create it with <see cref="Fixed"/> or <see cref="Percent"/>.</summary>
[Experimental("WLCM0001")]
public sealed record WlcmSplitRecipient
{
    private WlcmSplitRecipient(
        long recipientId,
        WlcmSplitRecipientType type,
        UzsAmount? amount,
        decimal? percent,
        string? description,
        IReadOnlyList<WlcmFiscalItem>? items,
        bool sendOfd)
    {
        RecipientId = recipientId;
        Type = type;
        Amount = amount;
        PercentShare = percent;
        Description = description;
        Items = items;
        SendOfd = sendOfd;
    }

    /// <summary>WLCM recipient ID.</summary>
    public long RecipientId { get; }

    /// <summary>Recipient type.</summary>
    public WlcmSplitRecipientType Type { get; }

    /// <summary>The fixed amount (so'm on the wire); null for a percent recipient.</summary>
    public UzsAmount? Amount { get; }

    /// <summary>The percent share; null for a fixed recipient.</summary>
    public decimal? PercentShare { get; }

    /// <summary>Free-text description.</summary>
    public string? Description { get; }

    /// <summary>Fiscal items for this recipient's share.</summary>
    public IReadOnlyList<WlcmFiscalItem>? Items { get; }

    /// <summary>Whether WLCM sends this share to the OFD.</summary>
    public bool SendOfd { get; }

    /// <summary>A recipient that gets a fixed amount.</summary>
    public static WlcmSplitRecipient Fixed(
        long recipientId,
        WlcmSplitRecipientType type,
        UzsAmount amount,
        string? description = null,
        IReadOnlyList<WlcmFiscalItem>? items = null,
        bool sendOfd = false)
        => new(recipientId, type, amount, null, description, items, sendOfd);

    /// <summary>A recipient that gets a percent of the payment.</summary>
    public static WlcmSplitRecipient Percent(
        long recipientId,
        WlcmSplitRecipientType type,
        decimal percent,
        string? description = null,
        IReadOnlyList<WlcmFiscalItem>? items = null,
        bool sendOfd = false)
        => new(recipientId, type, null, percent, description, items, sendOfd);
}

/// <summary>A split of one payment.</summary>
/// <param name="PaymentId">Payment ID.</param>
/// <param name="SplitType"><c>fixed</c> or <c>percent</c>, as WLCM sends it.</param>
/// <param name="TotalRecipients">Number of recipients.</param>
/// <param name="TotalSplitAmount">Total split amount (so'm on the wire).</param>
/// <param name="Splits">Per-recipient entries.</param>
[Experimental("WLCM0001")]
public sealed record WlcmSplitResult(
    long PaymentId,
    [property: JsonRequired] string SplitType,
    int TotalRecipients,
    [property: JsonConverter(typeof(SomNumberConverter))] UzsAmount TotalSplitAmount,
    [property: JsonRequired] IReadOnlyList<WlcmSplitEntry> Splits)
{
    /// <summary>Fields the package does not model.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }
}

/// <summary>One recipient's entry in a split.</summary>
/// <param name="Id">Entry ID.</param>
/// <param name="RecipientType">Recipient type as WLCM sends it.</param>
/// <param name="RecipientId">Recipient ID.</param>
/// <param name="SplitType"><c>fixed</c> or <c>percent</c>.</param>
/// <param name="Amount">Raw amount: a percent for a percent split, so'm for a fixed one.</param>
/// <param name="PercentValue">The percent, for a percent split.</param>
/// <param name="State">Numeric state.</param>
/// <param name="StateText">State text.</param>
[Experimental("WLCM0001")]
public sealed record WlcmSplitEntry(
    long Id,
    [property: JsonRequired] string RecipientType,
    long RecipientId,
    [property: JsonRequired] string SplitType,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] decimal Amount,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] decimal? PercentValue,
    int State,
    string? StateText);

[Experimental("WLCM0001")]
internal sealed record SplitBody(IReadOnlyList<SplitRecipientBody> Recipients);

[Experimental("WLCM0001")]
internal sealed record SplitRecipientBody(
    long RecipientId,
    WlcmSplitRecipientType RecipientType,
    string SplitType,
    decimal? Amount,
    string? Description,
    IReadOnlyList<WlcmFiscalItem>? Items,
    bool SendOfd);
