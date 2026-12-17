using System.Text.Json;

namespace Wlcm;

internal static class WlcmErrorParser
{
    private static readonly string[] TopLevelKeys = ["code", "error", "error_code", "detail"];

    /// <summary>
    /// Extracts the error code from an error body, or <c>null</c> when there is none. Only a code-shaped value counts,
    /// so a free-text <c>detail</c> is skipped and a later key (or none) supplies the code.
    /// </summary>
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
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // Not JSON, or a string that is not valid text (a lone surrogate): no code, and the status still reaches the caller.
            return null;
        }
    }

    /// <summary>
    /// A string that looks like a code (<c>^[a-z0-9_.-]{1,64}$</c>); free text such as <c>"Not Found"</c> is not a code.
    /// </summary>
    private static string? AsCode(JsonElement value)
        => value.ValueKind == JsonValueKind.String && value.GetString() is { } text && IsCodeShaped(text) ? text : null;

    private static bool IsCodeShaped(string text)
    {
        if (text.Length is 0 or > 64)
        {
            return false;
        }

        foreach (var c in text)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '.' or '-'))
            {
                return false;
            }
        }

        return true;
    }
}
