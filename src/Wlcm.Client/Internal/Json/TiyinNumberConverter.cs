using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wlcm;

/// <summary>JSON number in tiyin (integral; <c>50000.0</c> is accepted).</summary>
internal sealed class TiyinNumberConverter : JsonConverter<UzsAmount>
{
    public override UzsAmount Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetDecimal(out var value)
            || decimal.Truncate(value) != value || value < 0 || value > long.MaxValue)
        {
            throw new JsonException("Expected a non-negative integral number of tiyin.");
        }

        return UzsAmount.FromTiyin((long)value);
    }

    public override void Write(Utf8JsonWriter writer, UzsAmount value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value.Tiyin);
}
