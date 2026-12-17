using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Wlcm.Client.Tests;

public class WebhookParserTests
{
    private sealed record Vector(string Name, string Secret, string Body, bool Valid);

    private static readonly Dictionary<string, Vector> Fixture = LoadFixture();

    public static TheoryData<string> ValidVectors =>
        [.. Fixture.Values.Where(v => v.Valid).Select(v => v.Name)];

    public static TheoryData<string> InvalidVectors =>
        [.. Fixture.Values.Where(v => !v.Valid).Select(v => v.Name)];

    private static Dictionary<string, Vector> LoadFixture()
    {
        var file = System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", "webhook-vectors.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        return doc.RootElement.EnumerateArray().Select(e => new Vector(
            e.GetProperty("name").GetString()!,
            e.GetProperty("secret").GetString()!,
            e.GetProperty("body").GetString()!,
            e.GetProperty("valid").GetBoolean())).ToDictionary(v => v.Name);
    }

    private static WlcmWebhookEvent ParseVector(string name, WlcmWebhookParseOptions? options = null, TimeProvider? time = null)
    {
        var v = Fixture[name];
        return WlcmWebhookParser.Parse(Encoding.UTF8.GetBytes(v.Body), v.Secret, options, time);
    }

    private static WlcmWebhookError ErrorOf(string body, string secret = "k", WlcmWebhookParseOptions? options = null, TimeProvider? time = null) =>
        Assert.Throws<WlcmWebhookException>(() => WlcmWebhookParser.Parse(Encoding.UTF8.GetBytes(body), secret, options, time)).Error;

    private static string Hmac(string secret, string message) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(message)));

    [Fact]
    public void Fixture_HasVectors() => Assert.True(Fixture.Count >= 18);

    [Theory, MemberData(nameof(ValidVectors))]
    public void Parse_ValidVector_ReturnsEvent(string name) => Assert.NotNull(ParseVector(name));

    [Theory, MemberData(nameof(InvalidVectors))]
    public void Parse_InvalidVector_InvalidSignature(string name) =>
        Assert.Equal(WlcmWebhookError.InvalidSignature, Assert.Throws<WlcmWebhookException>(() => ParseVector(name)).Error);

    [Fact]
    public void Parse_PaymentSuccess_Fields()
    {
        var e = Assert.IsType<WlcmPaymentEvent>(ParseVector("payment-success"));
        Assert.Equal(15, e.OrderId);
        Assert.Equal(77, e.PaymentId);
        Assert.Equal(WlcmPaymentState.Success, e.State);
        Assert.Equal(99000, e.Amount.Tiyin);
        Assert.True(e.IsSuccess);
        Assert.Equal("inv-15", e.ExternalId);
        Assert.Equal(WlcmProvider.Click, e.Provider);
        Assert.Equal(1766000000123, e.Timestamp);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1766000000123), e.OccurredAt);
    }

    [Fact]
    public void Parse_PaymentCancelled_NotSuccess()
    {
        var e = Assert.IsType<WlcmPaymentEvent>(ParseVector("payment-cancelled"));
        Assert.Equal(WlcmPaymentState.CancelledAfterPayment, e.State);
        Assert.False(e.IsSuccess);
    }

    [Fact]
    public void Parse_StateTampered_InvalidSignature() =>
        Assert.Equal(WlcmWebhookError.InvalidSignature,
            Assert.Throws<WlcmWebhookException>(() => ParseVector("payment-success-state-tampered")).Error);

    [Fact]
    public void Parse_AmountTampered_StillValid_DocumentedUnsigned()
    {
        var e = Assert.IsType<WlcmPaymentEvent>(ParseVector("payment-success-amount-tampered"));
        Assert.Equal(100, e.Amount.Tiyin);
    }

    [Fact]
    public void Parse_UppercaseHexSignature_Accepted()
    {
        var v = Fixture["payment-success"];
        var sig = Hmac(v.Secret, "15:77:2:1766000000123");
        var body = v.Body.Replace(sig, sig.ToUpperInvariant(), StringComparison.Ordinal);
        Assert.NotEqual(v.Body, body);
        Assert.IsType<WlcmPaymentEvent>(WlcmWebhookParser.Parse(Encoding.UTF8.GetBytes(body), v.Secret));
    }

    [Fact]
    public void Parse_StringIds_Accepted()
    {
        var e = Assert.IsType<WlcmPaymentEvent>(ParseVector("payment-string-ids"));
        Assert.Equal(15, e.OrderId);
        Assert.Equal(77, e.PaymentId);
    }

    [Fact]
    public void Parse_NullExternalId_Optional()
    {
        var e = Assert.IsType<WlcmPaymentEvent>(ParseVector("payment-null-external-id"));
        Assert.Null(e.ExternalId);
        Assert.Null(e.Provider);
        Assert.Equal(5000050, e.Amount.Tiyin);
    }

    [Fact]
    public void Parse_AmountAsNumber_Accepted()
    {
        var sig = Hmac("k", "1:2:2:1000");
        var e = Assert.IsType<WlcmPaymentEvent>(WlcmWebhookParser.Parse(
            Encoding.UTF8.GetBytes($$"""{"order_id":1,"payment_id":2,"state":2,"amount":990,"timestamp":1000,"signature":"{{sig}}"}"""), "k"));
        Assert.Equal(99000, e.Amount.Tiyin);
    }

    [Fact]
    public void Parse_PaymentWithoutAmount_MalformedJson()
    {
        var sig = Hmac("k", "1:2:2:1000");
        Assert.Equal(WlcmWebhookError.MalformedJson,
            ErrorOf($$"""{"order_id":1,"payment_id":2,"state":2,"timestamp":1000,"signature":"{{sig}}"}"""));
    }

    [Fact]
    public void Parse_WrongSecret_InvalidSignature()
    {
        var v = Fixture["payment-success"];
        Assert.Equal(WlcmWebhookError.InvalidSignature, ErrorOf(v.Body, "other-secret"));
    }

    [Theory]
    [InlineData("zz")]
    [InlineData("")]
    [InlineData("abcd")]
    [InlineData("ünïcödé")]
    public void Parse_BadSignatureShape_InvalidSignature(string sig) =>
        Assert.Equal(WlcmWebhookError.InvalidSignature,
            ErrorOf($$"""{"order_id":1,"payment_id":2,"state":2,"amount":"1.00","timestamp":1000,"signature":"{{sig}}"}"""));

    [Fact]
    public void Parse_NoSignature_MissingSignature() =>
        Assert.Equal(WlcmWebhookError.MissingSignature,
            ErrorOf("""{"order_id":1,"payment_id":2,"state":2,"amount":"1.00","timestamp":1000}"""));

    [Fact]
    public void Parse_SignatureNotString_MissingSignature() =>
        Assert.Equal(WlcmWebhookError.MissingSignature,
            ErrorOf("""{"order_id":1,"payment_id":2,"state":2,"amount":"1.00","timestamp":1000,"signature":5}"""));

    [Fact]
    public void Parse_NoOrderId_MissingSignedField() =>
        Assert.Equal(WlcmWebhookError.MissingSignedField,
            ErrorOf("""{"payment_id":2,"state":2,"amount":"1.00","timestamp":1000,"signature":"ab"}"""));

    [Fact]
    public void Parse_SignedFieldIsObject_MissingSignedField() =>
        Assert.Equal(WlcmWebhookError.MissingSignedField,
            ErrorOf("""{"order_id":{},"payment_id":2,"state":2,"amount":"1.00","timestamp":1000,"signature":"ab"}"""));

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("[1,2]")]
    [InlineData("\"text\"")]
    [InlineData("{\"a\":")]
    public void Parse_NotJsonObject_MalformedJson(string body) =>
        Assert.Equal(WlcmWebhookError.MalformedJson, ErrorOf(body));

    private const string Rest = "\"payment_id\":2,\"state\":2,\"amount\":\"1.00\",\"timestamp\":1000";

    public static TheoryData<byte[]> InvalidUtf8Bodies =>
    [
        // (a) raw 0xFF 0xFE inside the signature string
        (byte[])[.. Encoding.UTF8.GetBytes("{\"order_id\":1," + Rest + ",\"signature\":\""), 0xFF, 0xFE, .. "\"}"u8],
        // (b) lone surrogate escape in the signature
        Encoding.UTF8.GetBytes("{\"order_id\":1," + Rest + ",\"signature\":\"\\ud800\"}"),
        // (c) raw 0xC3 inside a signed string value
        (byte[])[.. Encoding.UTF8.GetBytes("{\"order_id\":\"1"), 0xC3, .. Encoding.UTF8.GetBytes("\"," + Rest + ",\"signature\":\"ab\"}")],
        // (d) lone low surrogate in a signed string value
        Encoding.UTF8.GetBytes("{\"order_id\":\"\\udc00\"," + Rest + ",\"signature\":\"ab\"}"),
        // (e) an unrelated property named with a lone surrogate
        Encoding.UTF8.GetBytes("{\"\\ud800\":1,\"order_id\":1," + Rest + ",\"signature\":\"ab\"}"),
    ];

    [Theory, MemberData(nameof(InvalidUtf8Bodies))]
    public void Parse_InvalidUtf8_MalformedJson(byte[] body) =>
        Assert.Equal(WlcmWebhookError.MalformedJson,
            Assert.Throws<WlcmWebhookException>(() => WlcmWebhookParser.Parse(body, "k")).Error);

    [Fact]
    public void Parse_NullAndBoolSignedValues_RenderedLikePython()
    {
        // state null -> "None"; the signed message uses Python str() of each value
        var sig = Hmac("k", "1:True:None:1000");
        var body = $$"""{"order_id":1,"payment_id":true,"state":null,"amount":"1.00","timestamp":1000,"signature":"{{sig}}"}""";
        // The signature verifies, so the failure is the typed stage (state is not a number): MalformedJson, not InvalidSignature.
        Assert.Equal(WlcmWebhookError.MalformedJson, ErrorOf(body));
    }

    [Fact]
    public void Parse_MaxAgeExceeded_Expired()
    {
        var time = new FakeTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(1766000000123).AddMinutes(10));
        var options = new WlcmWebhookParseOptions { MaxAge = TimeSpan.FromMinutes(5) };
        var v = Fixture["payment-success"];
        Assert.Equal(WlcmWebhookError.Expired, ErrorOf(v.Body, v.Secret, options, time));
    }

    [Fact]
    public void Parse_MaxAgeWithin_Accepted()
    {
        var time = new FakeTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(1766000000123).AddMinutes(4));
        var options = new WlcmWebhookParseOptions { MaxAge = TimeSpan.FromMinutes(5) };
        Assert.NotNull(ParseVector("payment-success", options, time));
    }

    [Fact]
    public void Parse_MaxAgeNull_NotChecked()
    {
        var time = new FakeTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(1766000000123).AddDays(400));
        Assert.NotNull(ParseVector("payment-success", null, time));
    }

    [Fact]
    public void Parse_FutureTimestampBeyondMaxAge_Expired()
    {
        var time = new FakeTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(1766000000123).AddMinutes(-10));
        var options = new WlcmWebhookParseOptions { MaxAge = TimeSpan.FromMinutes(5) };
        var v = Fixture["payment-success"];
        Assert.Equal(WlcmWebhookError.Expired, ErrorOf(v.Body, v.Secret, options, time));
    }

    [Fact]
    public void Parse_ExpiredIsCheckedAfterSignature()
    {
        var time = new FakeTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(1766000000123).AddDays(1));
        var options = new WlcmWebhookParseOptions { MaxAge = TimeSpan.FromMinutes(5) };
        Assert.Equal(WlcmWebhookError.InvalidSignature, ErrorOf(Fixture["payment-success"].Body, "wrong", options, time));
    }

    [Fact]
    public void Parse_SubscriptionEvent_Detected()
    {
        var e = Assert.IsType<WlcmSubscriptionEvent>(ParseVector("subscription-charged"));
        Assert.Equal(WlcmSubscriptionEventType.Charged, e.Event);
        Assert.Equal("sub-ord-9", e.ExternalOrderId);
        Assert.Equal("u-1", e.ExternalUserId);
        Assert.Equal(5, e.SubscriptionId);
        Assert.Equal(91, e.PaymentId);
        Assert.Equal("card-1", e.CardId);
        Assert.Equal("success", e.Status);
        Assert.Equal(4900000, e.Amount!.Value.Tiyin);
    }

    [Fact]
    public void Parse_SubscriptionChargeFailed_NullPayment()
    {
        var e = Assert.IsType<WlcmSubscriptionEvent>(ParseVector("subscription-charge-failed"));
        Assert.Equal(WlcmSubscriptionEventType.ChargeFailed, e.Event);
        Assert.Null(e.PaymentId);
    }

    [Fact]
    public void Parse_SubscriptionMinimalFields_OptionalsNull()
    {
        var sig = Hmac("k", "o-1:subscription.activated:1000");
        var e = Assert.IsType<WlcmSubscriptionEvent>(WlcmWebhookParser.Parse(Encoding.UTF8.GetBytes(
            $$"""{"event":"subscription.activated","external_order_id":"o-1","subscription_id":3,"timestamp":1000,"signature":"{{sig}}"}"""), "k"));
        Assert.Equal(WlcmSubscriptionEventType.Activated, e.Event);
        Assert.Null(e.Amount);
        Assert.Null(e.CardId);
        Assert.Null(e.Status);
    }

    [Fact]
    public void Parse_EmptySecret_Throws() =>
        Assert.Throws<ArgumentException>(() => WlcmWebhookParser.Parse("{}"u8, ""));

    [Fact]
    public void Exception_HasNoBodyOrSecret()
    {
        const string secret = "SECRET-VALUE-XYZ";
        const string marker = "BODY-MARKER-123";
        var bodies = new[]
        {
            $$"""{"marker":"{{marker}}" """,
            $$"""[{{marker.Length}}]""",
            $$"""{"order_id":1,"payment_id":2,"state":2,"amount":"1.00","timestamp":1000,"note":"{{marker}}"}""",
            $$"""{"payment_id":2,"state":2,"timestamp":1000,"note":"{{marker}}","signature":"{{marker}}"}""",
            $$"""{"order_id":1,"payment_id":2,"state":2,"amount":"1.00","timestamp":1000,"note":"{{marker}}","signature":"{{marker}}"}""",
            $$"""{"order_id":1,"payment_id":2,"state":2,"amount":"1.00","timestamp":1000,"note":"{{marker}}","signature":"{{Hmac(secret, "1:2:2:1000")}}"}""",
        };
        var options = new WlcmWebhookParseOptions { MaxAge = TimeSpan.FromSeconds(1) };
        var time = new FakeTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(5_000_000));
        var invalidUtf8 = new[]
        {
            (byte[])[.. "{\"order_id\":\"1"u8, 0xC3, .. "\",\"payment_id\":2,\"state\":2,\"timestamp\":1,\"signature\":\"ab\",\"note\":\""u8, .. Encoding.UTF8.GetBytes(marker), .. "\"}"u8],
        };
        foreach (var raw in invalidUtf8)
        {
            var ex = Assert.Throws<WlcmWebhookException>(() => WlcmWebhookParser.Parse(raw, secret, options, time));
            Assert.Equal(WlcmWebhookError.MalformedJson, ex.Error);
            Assert.DoesNotContain(marker, ex.Message + ex, StringComparison.Ordinal);
        }
        var seen = new HashSet<WlcmWebhookError>();
        foreach (var body in bodies)
        {
            var ex = Assert.Throws<WlcmWebhookException>(() =>
                WlcmWebhookParser.Parse(Encoding.UTF8.GetBytes(body), secret, options, time));
            seen.Add(ex.Error);
            var text = ex.Message + ex + ex.Error;
            Assert.DoesNotContain(marker, text, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
            Assert.DoesNotContain("1.00", ex.Message, StringComparison.Ordinal);
            Assert.Contains(ex.Error.ToString(), ex.Message, StringComparison.Ordinal);
        }
        Assert.Equal(Enum.GetValues<WlcmWebhookError>().Length, seen.Count);
    }
}
