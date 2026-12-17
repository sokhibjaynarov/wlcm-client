using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Wlcm;

/// <summary>
/// Reads <see cref="WlcmOptions"/> from a configuration section key by key: no configuration binder and no
/// reflection, so it stays trimming and AOT safe. A value that cannot be parsed is recorded on the options and
/// reported by <see cref="WlcmOptionsValidator"/>; the value itself never reaches a message.
/// </summary>
internal static class WlcmConfigurationReader
{
    public static void Read(IConfiguration section, WlcmOptions options)
    {
        if (NonEmpty(section, nameof(WlcmOptions.Environment)) is { } environment)
        {
            if (TryParseEnvironment(environment, out var parsed))
            {
                options.Environment = parsed;
            }
            else
            {
                options.AddConfigurationError("Wlcm: the configuration value Environment is not a known environment (Sandbox or Production).");
            }
        }

        if (section[nameof(WlcmOptions.ApiKey)] is { } apiKey)
        {
            options.ApiKey = apiKey;
        }

        if (section[nameof(WlcmOptions.ApiSecret)] is { } apiSecret)
        {
            options.ApiSecret = apiSecret;
        }

        if (NonEmpty(section, nameof(WlcmOptions.BaseAddress)) is { } baseAddress)
        {
            if (Uri.TryCreate(baseAddress, UriKind.Absolute, out var uri))
            {
                options.BaseAddress = uri;
            }
            else
            {
                options.AddConfigurationError("Wlcm: the configuration value BaseAddress is not an absolute URI.");
            }
        }

        if (NonEmpty(section, nameof(WlcmOptions.Timeout)) is { } timeout)
        {
            if (TimeSpan.TryParse(timeout, CultureInfo.InvariantCulture, out var parsed))
            {
                options.Timeout = parsed;
            }
            else
            {
                options.AddConfigurationError("Wlcm: the configuration value Timeout is not a time span (invariant format, for example 00:00:30).");
            }
        }
    }

    /// <summary>The trimmed value, or <see langword="null"/> when the key is absent or blank (the default stays).</summary>
    private static string? NonEmpty(IConfiguration section, string key) =>
        section[key] is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    /// <summary>Accepts an environment name only (case-insensitive); numbers and flag lists are refused.</summary>
    private static bool TryParseEnvironment(string value, out WlcmEnvironment environment)
    {
        foreach (var name in Enum.GetNames<WlcmEnvironment>())
        {
            if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase))
            {
                return Enum.TryParse(name, out environment);
            }
        }

        environment = default;
        return false;
    }
}

/// <summary>Signals <see cref="IOptionsMonitor{TOptions}"/> to rebuild <see cref="WlcmOptions"/> when the configuration reloads.</summary>
internal sealed class WlcmConfigurationChangeTokenSource(IConfiguration configuration) : IOptionsChangeTokenSource<WlcmOptions>
{
    public string Name => Options.DefaultName;

    public IChangeToken GetChangeToken() => configuration.GetReloadToken();
}
