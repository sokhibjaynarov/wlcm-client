using Microsoft.Extensions.Options;

namespace Wlcm;

/// <summary>Checks <see cref="WlcmOptions"/>; messages never contain the key or the secret.</summary>
internal sealed class WlcmOptionsValidator : IValidateOptions<WlcmOptions>
{
    /// <summary>The longest per-request timeout: far above any WLCM call, far below what <see cref="HttpClient"/> refuses.</summary>
    internal static readonly TimeSpan MaxTimeout = TimeSpan.FromMinutes(10);

    public ValidateOptionsResult Validate(string? name, WlcmOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string>? failures = options.ConfigurationErrors is { } configurationErrors ? [.. configurationErrors] : null;

        if (string.IsNullOrEmpty(options.ApiKey) != string.IsNullOrEmpty(options.ApiSecret))
        {
            (failures ??= []).Add("Wlcm: ApiKey and ApiSecret must be both set or both empty.");
        }
        else if (!string.IsNullOrEmpty(options.ApiKey) && !(WlcmCredentials.IsToken(options.ApiKey) && WlcmCredentials.IsToken(options.ApiSecret)))
        {
            (failures ??= []).Add($"Wlcm: ApiKey and ApiSecret {WlcmCredentials.TokenRule}.");
        }

        if (options.BaseAddress is { } address && !IsHttpsRoot(address))
        {
            // The signature covers the request path: a base address with a path of its own would sign another path.
            (failures ??= []).Add("Wlcm: BaseAddress must be an absolute https URI without a path, query or fragment.");
        }

        if (options.Timeout <= TimeSpan.Zero || options.Timeout > MaxTimeout)
        {
            (failures ??= []).Add("Wlcm: Timeout must be greater than zero and at most 10 minutes.");
        }

        if (!Enum.IsDefined(options.Environment))
        {
            (failures ??= []).Add("Wlcm: Environment is not a known value.");
        }

        return failures is null ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsHttpsRoot(Uri address) =>
        address.IsAbsoluteUri
        && address.Scheme == Uri.UriSchemeHttps
        && address.AbsolutePath == "/"
        && address.Query.Length == 0
        && address.Fragment.Length == 0
        && address.UserInfo.Length == 0;
}
