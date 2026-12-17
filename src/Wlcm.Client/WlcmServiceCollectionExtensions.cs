using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Wlcm;

/// <summary>Registers the WLCM client.</summary>
public static class WlcmServiceCollectionExtensions
{
    internal const string HttpClientName = "Wlcm";
    internal const string LogCategory = "Wlcm";

    /// <summary>
    /// Registers <see cref="IWlcmClient"/> and <see cref="IWlcmClientFactory"/> with options set by
    /// <paramref name="configure"/>. The returned builder configures the named <c>"Wlcm"</c>
    /// <see cref="HttpClient"/> (proxy, primary handler).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The options are built once and cached: this overload does not observe configuration reloads, so a key read
    /// from configuration inside <paramref name="configure"/> keeps its first value until a restart. To rotate the
    /// key without a restart, use <see cref="AddWlcm(IServiceCollection, IConfiguration)"/> or
    /// <see cref="IWlcmClientFactory"/>.
    /// </para>
    /// <para>
    /// The package never retries. If you add a resilience handler, disable it for unsafe methods
    /// (<c>DisableForUnsafeHttpMethods()</c>).
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    /// <returns>The builder of the named <c>"Wlcm"</c> <see cref="HttpClient"/>.</returns>
    public static IHttpClientBuilder AddWlcm(this IServiceCollection services, Action<WlcmOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        return AddWlcmCore(services, configure);
    }

    /// <summary>
    /// Registers <see cref="IWlcmClient"/> and <see cref="IWlcmClientFactory"/> with options read from a
    /// configuration section (for example <c>builder.Configuration.GetSection("Wlcm")</c>). The returned builder
    /// configures the named <c>"Wlcm"</c> <see cref="HttpClient"/> (proxy, primary handler).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Keys: <c>Environment</c> (<c>Sandbox</c> or <c>Production</c>, case-insensitive), <c>ApiKey</c>,
    /// <c>ApiSecret</c>, <c>BaseAddress</c> (absolute <c>https</c> URI) and <c>Timeout</c> (invariant time span, for
    /// example <c>00:00:30</c>). A missing or blank key keeps its default. A value that cannot be parsed fails options
    /// validation (on start, and on the first request after a reload) without the value in the message.
    /// </para>
    /// <para>
    /// The client reads the options on every request and they are rebuilt when the configuration reloads, so a new
    /// key applies to the next request without a restart. The package never retries; if you add a resilience
    /// handler, disable it for unsafe methods (<c>DisableForUnsafeHttpMethods()</c>).
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration section that holds the WLCM keys.</param>
    /// <returns>The builder of the named <c>"Wlcm"</c> <see cref="HttpClient"/>.</returns>
    public static IHttpClientBuilder AddWlcm(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IOptionsChangeTokenSource<WlcmOptions>>(new WlcmConfigurationChangeTokenSource(configuration));
        return AddWlcmCore(services, options => WlcmConfigurationReader.Read(configuration, options));
    }

    private static IHttpClientBuilder AddWlcmCore(IServiceCollection services, Action<WlcmOptions> configure)
    {
        services.AddOptions<WlcmOptions>().Configure(configure).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<WlcmOptions>, WlcmOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddTransient<WlcmSigningHandler>();
        services.TryAddSingleton<IWlcmClientFactory, WlcmClientFactory>();
        services.TryAddTransient<IWlcmClient>(sp =>
        {
            var monitor = sp.GetRequiredService<IOptionsMonitor<WlcmOptions>>();
            var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName);
            return new WlcmClient(new WlcmTransport(http, () => CurrentCredentials(monitor), sp.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory)));
        });

        var builder = services.AddHttpClient(HttpClientName)
            .ConfigureHttpClient((sp, client) =>
            {
                var options = sp.GetRequiredService<IOptionsMonitor<WlcmOptions>>().CurrentValue;
                client.BaseAddress = options.BaseAddress ?? WlcmEnvironments.DefaultBaseAddress(options.Environment);
                client.Timeout = options.Timeout;
            })
            .AddHttpMessageHandler<WlcmSigningHandler>();
        builder.RemoveAllLoggers();
        return builder;
    }

    private static WlcmCredentials CurrentCredentials(IOptionsMonitor<WlcmOptions> monitor)
    {
        var options = monitor.CurrentValue;
        if (string.IsNullOrEmpty(options.ApiKey) || string.IsNullOrEmpty(options.ApiSecret))
        {
            throw new InvalidOperationException("WLCM credentials are not configured: set WlcmOptions.ApiKey and ApiSecret, or use IWlcmClientFactory.");
        }

        return new WlcmCredentials(options.ApiKey, options.ApiSecret);
    }
}
