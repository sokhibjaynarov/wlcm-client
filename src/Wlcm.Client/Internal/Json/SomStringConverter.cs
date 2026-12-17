using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wlcm;

/// <summary>JSON string in so'm with two decimals, e.g. <c>"10.00"</c> (invariant culture).</summary>
internal sealed class SomStringConverter : JsonConverter<UzsAmount>
{
    public override UzsAmount Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String
            || !decimal.TryParse(reader.GetString(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            throw new JsonException("Expected a string with an amount of so'm, e.g. \"10.00\".");
        }

        try
        {
            return UzsAmount.FromSom(value);
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        {
            throw new JsonException("The so'm amount is out of range or has more than two decimal places.");
        }
    }

    public override void Write(Utf8JsonWriter writer, UzsAmount value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Som.ToString("0.00", CultureInfo.InvariantCulture));
}
