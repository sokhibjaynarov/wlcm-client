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
            if (WlcmEnvironments.TryParse(environment, out var parsed))
            {
                options.Environment = parsed;
            }
            else
            {
                options.AddConfigurationError("Wlcm: the configuration value Environment is not a known environment (Sandbox or Production).");
            }
        }

        // Trimmed: a secrets file or an environment variable often ends with a line break.
        if (section[nameof(WlcmOptions.ApiKey)] is { } apiKey)
        {
            options.ApiKey = apiKey.Trim();
        }

        if (section[nameof(WlcmOptions.ApiSecret)] is { } apiSecret)
        {
            options.ApiSecret = apiSecret.Trim();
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
            // TimeSpan.Parse reads a bare number as days ("30" is 30 days): insist on the h:mm:ss form.
            if (timeout.Contains(':', StringComparison.Ordinal) && TimeSpan.TryParse(timeout, CultureInfo.InvariantCulture, out var parsed))
            {
                options.Timeout = parsed;
            }
            else
            {
                options.AddConfigurationError("Wlcm: the configuration value Timeout is not a time span (hours:minutes:seconds, for example 00:00:30).");
            }
        }
    }

    /// <summary>The trimmed value, or <see langword="null"/> when the key is absent or blank (the default stays).</summary>
    private static string? NonEmpty(IConfiguration section, string key) =>
        section[key] is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}

/// <summary>Signals <see cref="IOptionsMonitor{TOptions}"/> to rebuild <see cref="WlcmOptions"/> when the configuration reloads.</summary>
internal sealed class WlcmConfigurationChangeTokenSource(IConfiguration configuration) : IOptionsChangeTokenSource<WlcmOptions>
{
    public string Name => Options.DefaultName;

    public IChangeToken GetChangeToken() => configuration.GetReloadToken();
}
