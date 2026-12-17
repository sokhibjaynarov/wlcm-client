using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wlcm;

/// <summary>JSON number in so'm (up to two decimal places).</summary>
internal sealed class SomNumberConverter : JsonConverter<UzsAmount>
{
    public override UzsAmount Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetDecimal(out var value))
        {
            throw new JsonException("Expected a number of so'm.");
        }

        try
        {
            return UzsAmount.FromSom(value);
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        {
            throw new JsonException("The so'm amount is negative, out of range or has more than two decimal places.");
        }
    }

    public override void Write(Utf8JsonWriter writer, UzsAmount value, JsonSerializerOptions options) =>
        // Dividing by 1.000…0m drops trailing zeros: 67.00 -> 67, 66.50 -> 66.5.
        writer.WriteNumberValue(value.Som / 1.000000000000000000000000000000m);
}
