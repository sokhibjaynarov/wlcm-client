namespace Wlcm.Webhooks;

/// <summary>Webhook registration (up to 3 per partner) and the delivery log.</summary>
public interface IWlcmWebhooks
{
    /// <summary>
    /// Registers a webhook. <paramref name="secretKey"/> is chosen by you (see <see cref="WlcmWebhookSecret.Generate"/>);
    /// WLCM signs deliveries with it.
    /// </summary>
    /// <exception cref="ArgumentException">The URL is not an absolute https URL or the secret is empty (nothing is sent).</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmWebhook> CreateAsync(Uri url, string secretKey, CancellationToken ct = default);

    /// <summary>Lists the partner's webhooks. Safe to repeat.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<IReadOnlyList<WlcmWebhook>> ListAsync(CancellationToken ct = default);

    /// <summary>Changes a webhook; only the fields that are set are sent.</summary>
    /// <exception cref="ArgumentException">Nothing to update, or the URL is not absolute https.</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmWebhook> UpdateAsync(long webhookId, UpdateWebhookRequest request, CancellationToken ct = default);

    /// <summary>Deletes a webhook.</summary>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task DeleteAsync(long webhookId, CancellationToken ct = default);

    /// <summary>Returns delivery attempts of a webhook. <paramref name="limit"/> is 1 to 100, <paramref name="offset"/> at least 0.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> or <paramref name="offset"/> is out of range.</exception>
    /// <exception cref="WlcmApiException">The call failed.</exception>
    Task<WlcmWebhookDeliveryPage> GetDeliveriesAsync(long webhookId, int limit = 20, int offset = 0, CancellationToken ct = default);
}
