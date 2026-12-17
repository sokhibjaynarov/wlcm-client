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
    /// Registers <see cref="IWlcmClient"/> and <see cref="IWlcmClientFactory"/>. The returned builder configures
    /// the named <c>"Wlcm"</c> <see cref="HttpClient"/> (proxy, primary handler). The client reads the key
    /// from <see cref="IOptionsMonitor{TOptions}"/> on every request, so a reload rotates it without a restart.
    /// </summary>
    /// <remarks>
    /// The package never retries. If you add a resilience handler, disable it for unsafe methods
    /// (<c>DisableForUnsafeHttpMethods()</c>).
    /// </remarks>
    public static IHttpClientBuilder AddWlcm(this IServiceCollection services, Action<WlcmOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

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
