using System.Globalization;
using System.Text.Json;

namespace Wlcm.Webhooks;

internal sealed class WlcmWebhooksClient(WlcmTransport transport) : IWlcmWebhooks
{
    public Task<WlcmWebhook> CreateAsync(Uri url, string secretKey, CancellationToken ct = default)
    {
        RequireHttps(url, nameof(url));
        if (string.IsNullOrWhiteSpace(secretKey))
        {
            throw new ArgumentException("The secret key must not be empty.", nameof(secretKey));
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(
            new CreateWebhookBody(url.OriginalString, secretKey), WlcmJsonContext.Default.CreateWebhookBody);
        return transport.SendAsync(HttpMethod.Post, WlcmPaths.Webhooks, body, WlcmJsonContext.Default.WlcmWebhook, ct);
    }

    public async Task<IReadOnlyList<WlcmWebhook>> ListAsync(CancellationToken ct = default)
    {
        var (status, root) = await transport.SendForJsonAsync(HttpMethod.Get, WlcmPaths.Webhooks, null, ct).ConfigureAwait(false);
        var array = root.ValueKind switch
        {
            JsonValueKind.Array => root,
            JsonValueKind.Object when root.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array => results,
            _ => default,
        };

        if (array.ValueKind == JsonValueKind.Array)
        {
            try
            {
                var list = new List<WlcmWebhook>(array.GetArrayLength());
                foreach (var item in array.EnumerateArray())
                {
                    var hook = item.Deserialize(WlcmJsonContext.Default.WlcmWebhook);
                    if (hook is null)
                    {
                        list = null;
                        break;
                    }

                    list.Add(hook);
                }

                if (list is not null)
                {
                    return list;
                }
            }
            catch (JsonException)
            {
                // Falls through to invalid_response; the body is never put into the exception.
            }
        }

        throw new WlcmApiException("GET", WlcmPaths.Webhooks, status, "invalid_response", null, outcomeUnknown: false);
    }

    public Task<WlcmWebhook> UpdateAsync(long webhookId, UpdateWebhookRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Url is null && request.IsActive is null)
        {
            throw new ArgumentException("Nothing to update.", nameof(request));
        }

        if (request.Url is not null)
        {
            RequireHttps(request.Url, nameof(request));
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(
            new UpdateWebhookBody(request.Url?.OriginalString, request.IsActive), WlcmJsonContext.Default.UpdateWebhookBody);
        return transport.SendAsync(HttpMethod.Patch, WlcmPaths.Webhook(webhookId), body, WlcmJsonContext.Default.WlcmWebhook, ct);
    }

    public Task DeleteAsync(long webhookId, CancellationToken ct = default)
        => transport.SendAsync(HttpMethod.Delete, WlcmPaths.Webhook(webhookId), null, ct);

    public Task<WlcmWebhookDeliveryPage> GetDeliveriesAsync(long webhookId, int limit = 20, int offset = 0, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 100);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);

        var path = string.Create(
            CultureInfo.InvariantCulture, $"{WlcmPaths.Webhook(webhookId, "events")}?limit={limit}&offset={offset}");
        return transport.SendAsync(HttpMethod.Get, path, null, WlcmJsonContext.Default.WlcmWebhookDeliveryPage, ct);
    }

    private static void RequireHttps(Uri url, string paramName)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!url.IsAbsoluteUri || url.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The webhook URL must be an absolute https URL.", paramName);
        }
    }
}
