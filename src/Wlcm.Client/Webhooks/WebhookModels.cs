using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wlcm.Webhooks;

/// <summary>Fields to change on a webhook. Only non-null fields are sent.</summary>
/// <param name="Url">New absolute https URL.</param>
/// <param name="IsActive">Enable or disable deliveries.</param>
public sealed record UpdateWebhookRequest(Uri? Url = null, bool? IsActive = null);

/// <summary>A registered webhook.</summary>
/// <param name="Id">Webhook ID.</param>
/// <param name="Url">Delivery URL.</param>
/// <param name="SecretKey">The signing secret, if WLCM returns it. Never logged or printed.</param>
/// <param name="Events">
/// Subscribed event names; an empty list means every event. <see langword="null"/> when WLCM sends none.
/// </param>
/// <param name="IsActive">Whether deliveries are enabled.</param>
/// <param name="LastTriggeredAt">Last delivery attempt time.</param>
/// <param name="LastStatusCode">HTTP status of the last delivery.</param>
/// <param name="CreatedAt">Creation time.</param>
public sealed record WlcmWebhook(
    [property: JsonRequired] long Id,
    [property: JsonRequired] Uri Url,
    string? SecretKey,
    IReadOnlyList<string>? Events,
    bool IsActive,
    DateTimeOffset? LastTriggeredAt,
    int? LastStatusCode,
    DateTimeOffset? CreatedAt)
{
    /// <summary>Fields the package does not model.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }

    // The secret stays out of logs and exception texts.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(System.Globalization.CultureInfo.InvariantCulture, $"Id = {Id}, IsActive = {IsActive}");
        return true;
    }
}

/// <summary>One page of delivery attempts.</summary>
/// <param name="Count">Total number of deliveries.</param>
/// <param name="Next">URL of the next page, if any.</param>
/// <param name="Previous">URL of the previous page, if any.</param>
/// <param name="Results">Deliveries on this page.</param>
public sealed record WlcmWebhookDeliveryPage(
    int Count,
    string? Next,
    string? Previous,
    [property: JsonRequired] IReadOnlyList<WlcmWebhookDelivery> Results);

/// <summary>One delivery of an event to a webhook.</summary>
/// <param name="EventType">Event name.</param>
/// <param name="Payload">The delivered JSON payload. Never printed by <c>ToString()</c>.</param>
/// <param name="Status">Delivery status.</param>
/// <param name="Attempts">Number of attempts so far.</param>
/// <param name="ResponseCode">HTTP status your endpoint answered with.</param>
/// <param name="ErrorMessage">Error text of the last failed attempt.</param>
/// <param name="NextRetryAt">When WLCM will retry next.</param>
public sealed record WlcmWebhookDelivery(
    [property: JsonRequired] string EventType,
    JsonElement Payload,
    [property: JsonRequired] string Status,
    int Attempts,
    int? ResponseCode,
    string? ErrorMessage,
    DateTimeOffset? NextRetryAt)
{
    /// <summary>Fields the package does not model.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }

    // The payload is a raw webhook body: keep it out of logs and exception texts.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(
            System.Globalization.CultureInfo.InvariantCulture,
            $"EventType = {EventType}, Status = {Status}, Attempts = {Attempts}, ResponseCode = {ResponseCode}, ErrorMessage = {ErrorMessage}, NextRetryAt = {NextRetryAt}");
        return true;
    }
}

internal sealed record CreateWebhookBody(string Url, string SecretKey)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Url = ").Append(Url);
        return true;
    }
}

internal sealed record UpdateWebhookBody(string? Url, bool? IsActive);
