using Microsoft.Extensions.Options;

namespace Wlcm;

/// <summary>Checks <see cref="WlcmOptions"/>; messages never contain the key or the secret.</summary>
internal sealed class WlcmOptionsValidator : IValidateOptions<WlcmOptions>
{
    public ValidateOptionsResult Validate(string? name, WlcmOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string>? failures = options.ConfigurationErrors is { } configurationErrors ? [.. configurationErrors] : null;

        if (string.IsNullOrEmpty(options.ApiKey) != string.IsNullOrEmpty(options.ApiSecret))
        {
            (failures ??= []).Add("Wlcm: ApiKey and ApiSecret must be both set or both empty.");
        }

        if (options.BaseAddress is { } address && (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps))
        {
            (failures ??= []).Add("Wlcm: BaseAddress must be an absolute https URI.");
        }

        if (options.Timeout <= TimeSpan.Zero)
        {
            (failures ??= []).Add("Wlcm: Timeout must be greater than zero.");
        }

        if (!Enum.IsDefined(options.Environment))
        {
            (failures ??= []).Add("Wlcm: Environment is not a known value.");
        }

        return failures is null ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
