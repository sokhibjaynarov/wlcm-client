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
    /// The package never retries, and a write is sent once: a retry handler added to this client (or to every client)
    /// cannot send a write a second time; that call fails with <see cref="WlcmApiException.OutcomeUnknown"/>. If you
    /// add a resilience handler, disable it for unsafe methods (<c>DisableForUnsafeHttpMethods()</c>), and do not add
    /// a hedging handler. Redirects are switched off on a <see cref="SocketsHttpHandler"/> or
    /// <see cref="HttpClientHandler"/> primary handler, also one of your own; a primary handler of any other type
    /// must not follow redirects itself.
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
    /// Keys: <c>Environment</c> (<c>Sandbox</c> or <c>Production</c> by name, case-insensitive), <c>ApiKey</c>,
    /// <c>ApiSecret</c> (surrounding white space is trimmed), <c>BaseAddress</c> (absolute <c>https</c> URI without a
    /// path) and <c>Timeout</c> (<c>hours:minutes:seconds</c>, for example <c>00:00:30</c>; at most 10 minutes; a bare
    /// number is refused). A missing or blank key keeps its default. A value that cannot be parsed fails options
    /// validation (on start, and on the first request after a reload) without the value in the message.
    /// </para>
    /// <para>
    /// The client reads the options on every request and they are rebuilt when the configuration reloads, so a new
    /// key applies to the next request without a restart. The package never retries and sends a write once, whatever
    /// retry handler is added; if you add a resilience handler, disable it for unsafe methods
    /// (<c>DisableForUnsafeHttpMethods()</c>), and do not add a hedging handler. Redirects are switched off on a
    /// <see cref="SocketsHttpHandler"/> or <see cref="HttpClientHandler"/> primary handler, also one of your own; a
    /// primary handler of any other type must not follow redirects itself.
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

        // Post-configure, so it runs after every handler the application adds to this client or to all clients.
        services.AddOptions<HttpClientFactoryOptions>(HttpClientName)
            .PostConfigure(options => options.HttpMessageHandlerBuilderActions.Add(SealPipeline));
        return builder;
    }

    /// <summary>
    /// The last step of building the handler chain: a write is sent once whatever retry handler sits above, and the
    /// two primary handler types of .NET stop following redirects (the signature covers the path, and the key must
    /// not travel to another address). A primary handler of another type is left as it is.
    /// </summary>
    private static void SealPipeline(HttpMessageHandlerBuilder builder)
    {
        if (!builder.AdditionalHandlers.OfType<WlcmSendOnceHandler>().Any())
        {
            builder.AdditionalHandlers.Add(new WlcmSendOnceHandler());
        }

        for (var handler = builder.PrimaryHandler; handler is not null; handler = (handler as DelegatingHandler)?.InnerHandler)
        {
            switch (handler)
            {
                case SocketsHttpHandler { AllowAutoRedirect: true } sockets:
                    sockets.AllowAutoRedirect = false;
                    break;
                case HttpClientHandler { AllowAutoRedirect: true } client:
                    client.AllowAutoRedirect = false;
                    break;
            }
        }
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
