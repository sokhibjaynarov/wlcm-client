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
/// <remarks>
/// <para>
/// A body is a subscription event only when its <c>event</c> field is a string that starts with
/// <c>subscription.</c>; every other body is checked as a payment event. So a payment body that carries some other
/// <c>event</c> value is still a payment, and the signed text of one kind can never be replayed as the other.
/// </para>
/// <para>
/// After the signature verifies, unsigned fields are read leniently: a missing, <c>null</c> or unreadable unsigned
/// value becomes <see langword="null"/> on the event, so a genuine event is never refused because of a field nobody
/// signed. A signed field that verified but cannot be converted to its type fails with
/// <see cref="WlcmWebhookError.InvalidPayload"/>.
/// </para>
/// </remarks>
public static class WlcmWebhookParser
{
    private const string SubscriptionEventPrefix = "subscription.";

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

                isSubscription = root.TryGetProperty("event", out var eventElement)
                    && eventElement.ValueKind == JsonValueKind.String
                    && eventElement.GetString() is { } eventName
                    && eventName.StartsWith(SubscriptionEventPrefix, StringComparison.Ordinal);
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
                // Verified, so the sender holds the secret: refuse with a kind WLCM retries, not as malformed input.
                throw new WlcmWebhookException(WlcmWebhookError.InvalidPayload);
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
        ExternalId: LenientString(root, "external_id"),
        OrderId: SignedLong(root, "order_id"),
        PaymentId: SignedNullableLong(root, "payment_id"),
        Amount: LenientAmount(root, "amount"),
        State: (WlcmPaymentState)checked((int)SignedLong(root, "state")),
        Provider: LenientString(root, "provider") is { } provider ? new WlcmProvider(provider) : null,
        Timestamp: SignedLong(root, "timestamp"));

    private static WlcmSubscriptionEvent BuildSubscription(JsonElement root) => new(
        Event: new WlcmSubscriptionEventType(SignedString(root, "event")),
        ExternalOrderId: SignedString(root, "external_order_id"),
        ExternalUserId: LenientString(root, "external_user_id"),
        SubscriptionId: LenientLong(root, "subscription_id"),
        PaymentId: LenientLong(root, "payment_id"),
        CardId: LenientString(root, "card_id"),
        Amount: LenientAmount(root, "amount"),
        Status: LenientString(root, "status"),
        Timestamp: SignedLong(root, "timestamp"));

    // Signed fields: present (the signature check already required them); a value that is not convertible throws.

    private static string SignedString(JsonElement root, string name) => AsString(root.GetProperty(name))
        ?? throw new FormatException("A signed field is not a string or a number.");

    private static long SignedLong(JsonElement root, string name) => AsLong(root.GetProperty(name))
        ?? throw new FormatException("A signed field is not an integer.");

    /// <summary>A signed integer that WLCM may send as <c>null</c> (signed as <c>None</c>).</summary>
    private static long? SignedNullableLong(JsonElement root, string name) =>
        root.GetProperty(name).ValueKind == JsonValueKind.Null ? null : SignedLong(root, name);

    // Unsigned fields: anything missing, null or unreadable becomes null.

    private static string? LenientString(JsonElement root, string name) => Lenient(root, name, AsString);

    private static long? LenientLong(JsonElement root, string name) => Lenient(root, name, AsLong);

    private static UzsAmount? LenientAmount(JsonElement root, string name) => Lenient(root, name, AsAmount);

    private static T? Lenient<T>(JsonElement root, string name, Func<JsonElement, T?> read)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            return default;
        }

        try
        {
            return read(value);
        }
        catch (InvalidOperationException)
        {
            // Invalid UTF-8 or a lone surrogate inside an unsigned string.
            return default;
        }
    }

    /// <summary>A string, or a number as its raw JSON text; <see langword="null"/> for any other kind.</summary>
    private static string? AsString(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetRawText(),
        _ => null,
    };

    private static long? AsLong(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt64(out var number) => number,
        JsonValueKind.String when long.TryParse(value.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) => number,
        _ => null,
    };

    /// <summary>A so'm amount from a JSON number or a numeric string; <see langword="null"/> when it is not a valid amount.</summary>
    private static UzsAmount? AsAmount(JsonElement value)
    {
        decimal som;
        switch (value.ValueKind)
        {
            case JsonValueKind.Number when value.TryGetDecimal(out var number):
                som = number;
                break;
            case JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed):
                som = parsed;
                break;
            default:
                return null;
        }

        try
        {
            return UzsAmount.FromSom(som);
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        {
            // Negative, a fractional tiyin or out of range: not an amount the event can carry.
            return null;
        }
    }
}
