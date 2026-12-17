using System.Security.Cryptography;
using System.Text;

namespace Wlcm;

/// <summary>Computes the WLCM request signature.</summary>
internal static class WlcmSignature
{
    /// <summary>Field separator of the signed message: one LF character (confirmed against the sandbox).</summary>
    public const string Separator = "\n";

    /// <summary>
    /// Builds the canonical path: the absolute path plus, when a query is present, the query pairs sorted
    /// by key then value and encoded like Python's <c>urllib.parse.urlencode</c>.
    /// </summary>
    /// <param name="requestUri">The absolute request URI (its query arrives percent-encoded).</param>
    public static string CanonicalPath(Uri requestUri)
    {
        ArgumentNullException.ThrowIfNull(requestUri);
        var path = requestUri.AbsolutePath;
        var query = requestUri.GetComponents(UriComponents.Query, UriFormat.UriEscaped);
        if (query.Length == 0)
        {
            return path;
        }

        var pairs = new List<(string Key, string Value)>();
        foreach (var segment in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = segment.IndexOf('=');
            var key = eq < 0 ? segment : segment[..eq];
            var value = eq < 0 ? string.Empty : segment[(eq + 1)..];
            pairs.Add((Decode(key), Decode(value)));
        }

        if (pairs.Count == 0)
        {
            return path;
        }

        pairs.Sort(static (a, b) =>
        {
            var byKey = string.CompareOrdinal(a.Key, b.Key);
            return byKey != 0 ? byKey : string.CompareOrdinal(a.Value, b.Value);
        });

        var sb = new StringBuilder(path).Append('?');
        for (var i = 0; i < pairs.Count; i++)
        {
            if (i > 0)
            {
                sb.Append('&');
            }

            Encode(sb, pairs[i].Key);
            sb.Append('=');
            Encode(sb, pairs[i].Value);
        }

        return sb.ToString();
    }

    /// <summary>Returns the lowercase hex HMAC-SHA256 signature of the request.</summary>
    public static string Compute(string apiSecret, string method, string canonicalPath, long timestampMs, ReadOnlySpan<byte> body)
    {
        var bodyHash = Convert.ToHexStringLower(SHA256.HashData(body));
        var message = string.Join(Separator, method, canonicalPath, timestampMs.ToString(System.Globalization.CultureInfo.InvariantCulture), bodyHash);
        return Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(apiSecret), Encoding.UTF8.GetBytes(message)));
    }

    // '+' means space in a query; then percent-decode as UTF-8.
    private static string Decode(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));

    // Python quote_plus: unreserved kept, space -> '+', every other UTF-8 byte -> %XX uppercase.
    private static void Encode(StringBuilder sb, string s)
    {
        foreach (var b in Encoding.UTF8.GetBytes(s))
        {
            var c = (char)b;
            if (b < 0x80 && (char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-' or '~'))
            {
                sb.Append(c);
            }
            else if (b == (byte)' ')
            {
                sb.Append('+');
            }
            else
            {
                sb.Append('%').Append(b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }
}
