using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wlcm;

/// <summary>A string-backed open value type (known constants plus any unknown value).</summary>
internal interface IWlcmStringValue<TSelf>
    where TSelf : IWlcmStringValue<TSelf>
{
    string Value { get; }

    static abstract TSelf From(string value);
}

/// <summary>Reads and writes an <see cref="IWlcmStringValue{TSelf}"/> as a plain JSON string; unknown values are accepted.</summary>
internal sealed class WlcmStringValueConverter<T> : JsonConverter<T>
    where T : struct, IWlcmStringValue<T>
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Expected a string.");
        }

        return T.From(reader.GetString()!);
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.Value);

    public override T ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => T.From(reader.GetString()!);

    public override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        => writer.WritePropertyName(value.Value);
}
