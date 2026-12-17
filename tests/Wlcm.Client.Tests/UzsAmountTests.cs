using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace Wlcm.Client.Tests;

public class UzsAmountTests
{
    [Fact] public void FromSom_Long_IsHundredTiyin() => Assert.Equal(9_900_000, UzsAmount.FromSom(99_000).Tiyin);
    [Fact] public void FromSom_Decimal_KeepsTiyin() => Assert.Equal(6624, UzsAmount.FromSom(66.24m).Tiyin);
    [Fact] public void FromSom_ThreeDecimals_Throws() => Assert.Throws<ArgumentException>(() => UzsAmount.FromSom(1.005m));
    [Fact] public void Negative_Throws() => Assert.Throws<ArgumentOutOfRangeException>(() => UzsAmount.FromTiyin(-1));
    [Fact] public void NegativeSom_Throws() => Assert.Throws<ArgumentOutOfRangeException>(() => UzsAmount.FromSom(-1m));
    [Fact] public void FromSom_Overflow_Throws() => Assert.Throws<OverflowException>(() => UzsAmount.FromSom(long.MaxValue));
    [Fact] public void FromSom_DecimalOverflow_Throws() => Assert.Throws<OverflowException>(() => UzsAmount.FromSom(decimal.MaxValue - 1));
    [Fact] public void WholeSom_WithTiyin_Throws() => Assert.Throws<InvalidOperationException>(() => UzsAmount.FromTiyin(6624).ToWholeSom());
    [Fact] public void WholeSom_Whole_Returns() => Assert.Equal(66, UzsAmount.FromTiyin(6600).ToWholeSom());
    [Fact] public void IsWholeSom() { Assert.True(UzsAmount.FromTiyin(6600).IsWholeSom); Assert.False(UzsAmount.FromTiyin(6624).IsWholeSom); }
    [Fact] public void Som_IsDecimal() => Assert.Equal(66.24m, UzsAmount.FromTiyin(6624).Som);
    [Fact] public void ToString_Invariant() => Assert.Equal("66.24 UZS", UzsAmount.FromTiyin(6624).ToString());
    [Fact] public void ToString_PadsTiyin() => Assert.Equal("1234.50 UZS", UzsAmount.FromTiyin(123450).ToString());
    [Fact] public void ToString_IgnoresCulture()
    {
        var old = CultureInfo.CurrentCulture;
        try { CultureInfo.CurrentCulture = new CultureInfo("ru-RU"); Assert.Equal("66.24 UZS", UzsAmount.FromTiyin(6624).ToString()); }
        finally { CultureInfo.CurrentCulture = old; }
    }
    [Fact] public void CompareTo_Orders() => Assert.True(UzsAmount.FromTiyin(1).CompareTo(UzsAmount.FromTiyin(2)) < 0);


    private static JsonSerializerOptions Options(Type converter) =>
        new() { Converters = { (JsonConverter)Activator.CreateInstance(converter, nonPublic: true)! } };

    [Theory]
    [InlineData(typeof(TiyinNumberConverter), 50000, "50000")]
    [InlineData(typeof(SomNumberConverter), 6700, "67")]
    [InlineData(typeof(SomNumberConverter), 6624, "66.24")]
    [InlineData(typeof(SomStringConverter), 1000, "\"10.00\"")]
    public void Converters_Write(Type converter, long tiyin, string json) =>
        Assert.Equal(json, JsonSerializer.Serialize(UzsAmount.FromTiyin(tiyin), Options(converter)));

    [Theory]
    [InlineData(typeof(TiyinNumberConverter), "50000.0", 50000)]
    [InlineData(typeof(TiyinNumberConverter), "50000", 50000)]
    [InlineData(typeof(SomNumberConverter), "500.00", 50000)]
    [InlineData(typeof(SomNumberConverter), "66.24", 6624)]
    [InlineData(typeof(SomNumberConverter), "\"500.00\"", 50000)]
    [InlineData(typeof(SomNumberConverter), "\"500\"", 50000)]
    [InlineData(typeof(SomStringConverter), "\"10.00\"", 1000)]
    [InlineData(typeof(SomStringConverter), "\"10\"", 1000)]
    public void Converters_Read(Type converter, string json, long tiyin) =>
        Assert.Equal(tiyin, JsonSerializer.Deserialize<UzsAmount>(json, Options(converter)).Tiyin);

    [Theory]
    [InlineData(typeof(TiyinNumberConverter), "50000.5")]
    [InlineData(typeof(TiyinNumberConverter), "\"5\"")]
    [InlineData(typeof(TiyinNumberConverter), "-1")]
    [InlineData(typeof(SomNumberConverter), "1.005")]
    [InlineData(typeof(SomNumberConverter), "-1")]
    [InlineData(typeof(SomNumberConverter), "\"abc\"")]
    [InlineData(typeof(SomNumberConverter), "\"1.005\"")]
    [InlineData(typeof(SomStringConverter), "\"1.005\"")]
    [InlineData(typeof(SomStringConverter), "\"abc\"")]
    [InlineData(typeof(SomStringConverter), "10")]
    public void Converters_Read_Invalid_ThrowsJsonException(Type converter, string json) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<UzsAmount>(json, Options(converter)));

    // Outside WLCM's wire models (an application that stores an event or returns an amount): plain JsonSerializer.

    private sealed record Stored(UzsAmount Amount, UzsAmount? Optional);

    [Theory]
    [InlineData(0, """{"tiyin":0}""")]
    [InlineData(99_000_00, """{"tiyin":9900000}""")]
    [InlineData(5_000_050, """{"tiyin":5000050}""")]
    public void Json_Default_WritesTiyinObject(long tiyin, string json) =>
        Assert.Equal(json, JsonSerializer.Serialize(UzsAmount.FromTiyin(tiyin)));

    [Theory]
    [InlineData(0)]
    [InlineData(99_000_00)]
    [InlineData(5_000_050)]
    public void Json_Default_RoundTrips(long tiyin)
    {
        var stored = new Stored(UzsAmount.FromTiyin(tiyin), UzsAmount.FromTiyin(tiyin));
        var read = JsonSerializer.Deserialize<Stored>(JsonSerializer.Serialize(stored));
        Assert.Equal(stored, read);
    }

    [Fact]
    public void Json_Default_NullOptionalAmount_RoundTrips()
    {
        var read = JsonSerializer.Deserialize<Stored>(JsonSerializer.Serialize(new Stored(UzsAmount.FromSom(1), null)));
        Assert.Equal(new Stored(UzsAmount.FromSom(1), null), read);
    }

    [Fact]
    public void Json_Default_PaymentEventWithTiyin_Serializes()
    {
        var e = new WlcmPaymentEvent("inv-1", 15, 77, UzsAmount.FromTiyin(5_000_050), WlcmPaymentState.Success, WlcmProvider.Click, 1766000000123);
        Assert.Contains("\"Amount\":{\"tiyin\":5000050}", JsonSerializer.Serialize(e), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"tiyin":150,"Som":1.5,"IsWholeSom":false}""", 150)]
    [InlineData("""{"Tiyin":150}""", 150)]
    [InlineData("""{"note":{"a":[1]},"tiyin":7}""", 7)]
    public void Json_Default_Read_IgnoresOtherProperties(string json, long tiyin) =>
        Assert.Equal(tiyin, JsonSerializer.Deserialize<UzsAmount>(json).Tiyin);

    [Theory]
    [InlineData("5")]
    [InlineData("\"5\"")]
    [InlineData("{}")]
    [InlineData("""{"tiyin":-1}""")]
    [InlineData("""{"tiyin":1.5}""")]
    [InlineData("""{"tiyin":"5"}""")]
    [InlineData("""{"tiyin":null}""")]
    [InlineData("[5]")]
    public void Json_Default_Read_Invalid_ThrowsJsonException(string json) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<UzsAmount>(json));
}
