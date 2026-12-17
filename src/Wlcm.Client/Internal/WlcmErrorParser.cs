using System.Text.Json;

namespace Wlcm;

internal static class WlcmErrorParser
{
    private static readonly string[] TopLevelKeys = ["code", "error", "error_code", "detail"];

    /// <summary>Extracts the error code from an error body, or <c>null</c> when there is none.</summary>
    public static string? Parse(ReadOnlySpan<byte> body)
    {
        try
        {
            var reader = new Utf8JsonReader(body);
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            foreach (var key in TopLevelKeys)
            {
                if (root.TryGetProperty(key, out var value) && AsCode(value) is { } code)
                {
                    return code;
                }
            }

            if (root.TryGetProperty("detail", out var detail)
                && detail.ValueKind == JsonValueKind.Object
                && detail.TryGetProperty("code", out var nested))
            {
                return AsCode(nested);
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? AsCode(JsonElement value)
        => value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;
}
