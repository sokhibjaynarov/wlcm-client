using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wlcm.Partner;

/// <summary>A WLCM partner profile.</summary>
/// <param name="Id">Partner ID.</param>
/// <param name="Name">Partner name.</param>
/// <param name="CompanyName">Company name, if set.</param>
/// <param name="ReceiptItemName">Default receipt item name, if set.</param>
/// <param name="Email">Contact email as stored (not validated).</param>
/// <param name="Phone">Contact phone.</param>
/// <param name="PartnerType">Partner type (may be empty).</param>
/// <param name="Status">Status as a string (for example <c>"1"</c>).</param>
/// <param name="IsActive">Whether the partner is active.</param>
/// <param name="CreatedAt">Creation time.</param>
/// <param name="ShortId">Short partner ID.</param>
/// <param name="CancelPaymentEnabled">Whether payment cancellation is enabled.</param>
/// <param name="ShowPhoneNumber">Whether the payer's phone number is shown.</param>
public sealed record WlcmPartner(
    [property: JsonRequired] long Id,
    [property: JsonRequired] string Name,
    string? CompanyName,
    string? ReceiptItemName,
    string? Email,
    string? Phone,
    string? PartnerType,
    string? Status,
    bool IsActive,
    DateTimeOffset? CreatedAt,
    string? ShortId,
    bool CancelPaymentEnabled,
    bool ShowPhoneNumber)
{
    /// <summary>Fields the package does not model (<c>sub_partners</c> and undocumented ones).</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }

    // Contact details stay out of logs and exception texts.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(System.Globalization.CultureInfo.InvariantCulture, $"Id = {Id}, Name = {Name}, IsActive = {IsActive}");
        return true;
    }
}
