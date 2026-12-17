namespace Wlcm;

/// <summary>Settings for the WLCM client registered by <c>AddWlcm</c>.</summary>
public sealed class WlcmOptions
{
    /// <summary>Which WLCM environment to talk to. Default: <see cref="WlcmEnvironment.Sandbox"/>.</summary>
    public WlcmEnvironment Environment { get; set; } = WlcmEnvironment.Sandbox;

    /// <summary>
    /// The partner API key: printable ASCII without white space. Leave empty together with <see cref="ApiSecret"/> when
    /// only <see cref="IWlcmClientFactory"/> is used.
    /// </summary>
    public string ApiKey { get; set; } = "";

    /// <summary>The partner API secret: printable ASCII without white space.</summary>
    public string ApiSecret { get; set; } = "";

    /// <summary>
    /// Overrides the environment's address. Must be an absolute <c>https</c> URI without a path, query or fragment
    /// (the request signature covers the path).
    /// </summary>
    public Uri? BaseAddress { get; set; }

    /// <summary>Per-request timeout: above zero, at most 10 minutes. Default: 30 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Configuration values that could not be parsed; reported by the validator, never with the value.</summary>
    internal List<string>? ConfigurationErrors { get; private set; }

    internal void AddConfigurationError(string message) => (ConfigurationErrors ??= []).Add(message);
}
