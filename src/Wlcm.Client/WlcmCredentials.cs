namespace Wlcm;

/// <summary>API key and secret issued by WLCM onboarding.</summary>
/// <param name="ApiKey">Key sent as <c>X-API-Key</c>; never printed or logged by the package.</param>
/// <param name="ApiSecret">Secret used to sign requests; never printed or logged.</param>
public sealed record WlcmCredentials(string ApiKey, string ApiSecret)
{
    internal const string TokenRule = "must be printable ASCII without white space";

    /// <inheritdoc />
    public override string ToString() => "WlcmCredentials { ApiKey = ***, ApiSecret = *** }";

    /// <summary>
    /// True for a non-empty value of printable ASCII without white space. A line break or a space copied along with a
    /// key cannot be sent as a header, and inside a secret it silently changes every signature.
    /// </summary>
    internal static bool IsToken(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        foreach (var c in value)
        {
            if (c is < '!' or > '~')
            {
                return false;
            }
        }

        return true;
    }
}
