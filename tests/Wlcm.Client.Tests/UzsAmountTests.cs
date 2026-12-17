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
    [Fact] public void WholeSom_WithTiyin_Throws() => Assert.Throws<InvalidOperationException>(() => UzsAmount.FromTiyin(6624).WholeSom);
    [Fact] public void WholeSom_Whole_Returns() => Assert.Equal(66, UzsAmount.FromTiyin(6600).WholeSom);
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
}
