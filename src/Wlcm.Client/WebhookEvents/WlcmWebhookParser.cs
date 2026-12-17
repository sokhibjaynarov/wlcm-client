using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Wlcm;

/// <summary>
/// Verifies and parses an incoming WLCM webhook. The signature is the body field <c>signature</c> (lowercase hex
/// HMAC-SHA256 with the webhook <c>secret_key</c>) over <c>{order_id}:{payment_id}:{state}:{timestamp}</c> for
/// payment events, or <c>{external_order_id}:{event}:{timestamp}</c> for subscription events.
/// </summary>
public static class WlcmWebhookParser
{
    /// <summary>Verifies <paramref name="body"/> and returns the typed event.</summary>
    /// <param name="body">The raw request body (UTF-8 JSON).</param>
    /// <param name="secretKey">The webhook secret key.</param>
    /// <param name="options">Optional checks such as <see cref="WlcmWebhookParseOptions.MaxAge"/>.</param>
    /// <param name="timeProvider">The clock for the age check; the system clock by default.</param>
    /// <returns>A <see cref="WlcmPaymentEvent"/> or a <see cref="WlcmSubscriptionEvent"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="secretKey"/> is empty.</exception>
    /// <exception cref="WlcmWebhookException">The body failed verification or parsing.</exception>
    public static WlcmWebhookEvent Parse(
        ReadOnlySpan<byte> body,
        string secretKey,
        WlcmWebhookParseOptions? options = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(secretKey);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body.ToArray());
        }
        catch (JsonException)
        {
            throw new WlcmWebhookException(WlcmWebhookError.MalformedJson);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new WlcmWebhookException(WlcmWebhookError.MalformedJson);
            }

            byte[] expected;
            byte[] received;
            bool isSubscription;
            try
            {
                if (!root.TryGetProperty("signature", out var signatureElement) || signatureElement.ValueKind != JsonValueKind.String)
                {
                    throw new WlcmWebhookException(WlcmWebhookError.MissingSignature);
                }

                isSubscription = root.TryGetProperty("event", out _);
                var message = isSubscription
                    ? string.Join(':', Signed(root, "external_order_id"), Signed(root, "event"), Signed(root, "timestamp"))
                    : string.Join(':', Signed(root, "order_id"), Signed(root, "payment_id"), Signed(root, "state"), Signed(root, "timestamp"));

                expected = Encoding.ASCII.GetBytes(Convert.ToHexStringLower(
                    HMACSHA256.HashData(Encoding.UTF8.GetBytes(secretKey), Encoding.UTF8.GetBytes(message))));
                received = Encoding.UTF8.GetBytes((signatureElement.GetString() ?? string.Empty).ToLowerInvariant());
            }
            catch (InvalidOperationException)
            {
                // Invalid UTF-8 or a lone surrogate in a string or property name: unauthenticated input.
                throw new WlcmWebhookException(WlcmWebhookError.MalformedJson);
            }

            if (!CryptographicOperations.FixedTimeEquals(expected, received))
            {
                throw new WlcmWebhookException(WlcmWebhookError.InvalidSignature);
            }

            WlcmWebhookEvent parsed;
            try
            {
                parsed = isSubscription ? BuildSubscription(root) : BuildPayment(root);
            }
            catch (Exception e) when (e is FormatException or InvalidOperationException or OverflowException or ArgumentException or KeyNotFoundException)
            {
                throw new WlcmWebhookException(WlcmWebhookError.MalformedJson);
            }

            if (options?.MaxAge is { } maxAge)
            {
                var nowMs = (timeProvider ?? TimeProvider.System).GetUtcNow().ToUnixTimeMilliseconds();
                if (Math.Abs((double)nowMs - parsed.Timestamp) > maxAge.TotalMilliseconds)
                {
                    throw new WlcmWebhookException(WlcmWebhookError.Expired);
                }
            }

            return parsed;
        }
    }

    /// <summary>The value as Python <c>str()</c> renders it; a missing or composite value is an error.</summary>
    private static string Signed(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            throw new WlcmWebhookException(WlcmWebhookError.MissingSignedField);
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "True",
            JsonValueKind.False => "False",
            JsonValueKind.Null => "None",
            _ => throw new WlcmWebhookException(WlcmWebhookError.MissingSignedField),
        };
    }

    private static WlcmPaymentEvent BuildPayment(JsonElement root) => new(
        ExternalId: OptionalString(root, "external_id"),
        OrderId: RequiredLong(root, "order_id"),
        PaymentId: RequiredLong(root, "payment_id"),
        Amount: RequiredAmount(root, "amount"),
        State: (WlcmPaymentState)checked((int)RequiredLong(root, "state")),
        Provider: OptionalString(root, "provider") is { } provider ? new WlcmProvider(provider) : null,
        Timestamp: RequiredLong(root, "timestamp"));

    private static WlcmSubscriptionEvent BuildSubscription(JsonElement root)
    {
        var amount = Optional(root, "amount") is { } amountElement ? ToAmount(amountElement) : (UzsAmount?)null;
        return new WlcmSubscriptionEvent(
            Event: new WlcmSubscriptionEventType(RequiredString(root, "event")),
            ExternalOrderId: RequiredString(root, "external_order_id"),
            ExternalUserId: OptionalString(root, "external_user_id"),
            SubscriptionId: RequiredLong(root, "subscription_id"),
            PaymentId: Optional(root, "payment_id") is { } paymentId ? ToLong(paymentId) : null,
            CardId: OptionalString(root, "card_id"),
            Amount: amount,
            Status: OptionalString(root, "status"),
            Timestamp: RequiredLong(root, "timestamp"));
    }

    private static JsonElement? Optional(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

    private static JsonElement Required(JsonElement root, string name) =>
        Optional(root, name) ?? throw new FormatException("A required field is missing.");

    private static string RequiredString(JsonElement root, string name) =>
        Required(root, name) is { ValueKind: JsonValueKind.String } value
            ? value.GetString()!
            : throw new FormatException("A required field is not a string.");

    private static string? OptionalString(JsonElement root, string name) =>
        Optional(root, name) is not { } value
            ? null
            : value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => throw new FormatException("An optional field has an unexpected type."),
            };

    private static long RequiredLong(JsonElement root, string name) => ToLong(Required(root, name));

    private static long ToLong(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt64(out var number) => number,
        JsonValueKind.String when long.TryParse(value.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) => number,
        _ => throw new FormatException("A field is not an integer."),
    };

    private static UzsAmount RequiredAmount(JsonElement root, string name) => ToAmount(Required(root, name));

    private static UzsAmount ToAmount(JsonElement value)
    {
        decimal som;
        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                som = value.GetDecimal();
                break;
            case JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed):
                som = parsed;
                break;
            default:
                throw new FormatException("A field is not an amount.");
        }

        return UzsAmount.FromSom(som);
    }
}
