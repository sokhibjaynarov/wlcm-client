using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wlcm;

/// <summary>
/// The JSON form of a <see cref="UzsAmount"/> everywhere except WLCM's own requests and responses: an object with the
/// amount in tiyin, <c>{"tiyin":9900000}</c>. Applied to the type, so <c>JsonSerializer</c> uses it without any set-up;
/// add it to a source-generated context's converters only if you replace the default.
/// </summary>
/// <remarks>
/// Reading takes the <c>tiyin</c> property (also <c>Tiyin</c>) and skips any other property. A bare number is refused on
/// purpose: it does not say whether it is so'm or tiyin.
/// </remarks>
public sealed class UzsAmountJsonConverter : JsonConverter<UzsAmount>
{
    /// <inheritdoc />
    public override UzsAmount Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected an amount object with a \"tiyin\" property.");
        }

        long? tiyin = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var isTiyin = reader.ValueTextEquals("tiyin"u8) || reader.ValueTextEquals("Tiyin"u8);
            if (!reader.Read())
            {
                break;
            }

            if (!isTiyin)
            {
                if (!reader.TrySkip())
                {
                    break;
                }

                continue;
            }

            if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt64(out var value) || value < 0)
            {
                throw new JsonException("\"tiyin\" must be a non-negative whole number.");
            }

            tiyin = value;
        }

        if (reader.TokenType != JsonTokenType.EndObject || tiyin is null)
        {
            throw new JsonException("Expected an amount object with a \"tiyin\" property.");
        }

        return UzsAmount.FromTiyin(tiyin.Value);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, UzsAmount value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartObject();
        writer.WriteNumber("tiyin"u8, value.Tiyin);
        writer.WriteEndObject();
    }
}
