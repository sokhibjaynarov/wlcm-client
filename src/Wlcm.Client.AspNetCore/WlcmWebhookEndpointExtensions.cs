using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Wlcm.AspNetCore;

/// <summary>Maps the WLCM webhook endpoint.</summary>
public static partial class WlcmWebhookEndpointExtensions
{
    private const int MaxBodyBytes = 64 * 1024;
    private const string LogCategory = "Wlcm.AspNetCore.Webhook";

    /// <summary>
    /// Maps a <c>POST</c> endpoint that verifies the WLCM webhook signature and calls <typeparamref name="THandler"/>.
    /// Answers <c>200</c> with an empty body on success, <c>400</c> for a body that is not a JSON object, <c>401</c>
    /// for a failed verification or an event older than <see cref="WlcmWebhookParseOptions.MaxAge"/> (WLCM does not
    /// retry either), <c>413</c> above 64 KB, and <c>500</c> when a verified payload cannot be read
    /// (<see cref="WlcmWebhookError.InvalidPayload"/>) or the handler throws (WLCM retries those).
    /// </summary>
    /// <typeparam name="THandler">The handler, resolved from the request scope.</typeparam>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="pattern">The route pattern.</param>
    /// <param name="secretKey">The webhook <c>secret_key</c>.</param>
    /// <param name="options">Optional verification checks such as the maximum event age.</param>
    /// <returns>The endpoint convention builder; anonymous access and API-description exclusion are already applied.</returns>
    /// <exception cref="ArgumentException"><paramref name="secretKey"/> is empty.</exception>
    /// <exception cref="InvalidOperationException"><typeparamref name="THandler"/> is not registered in the service collection under its own type.</exception>
    public static RouteHandlerBuilder MapWlcmWebhook<THandler>(
        this IEndpointRouteBuilder endpoints,
        string pattern,
        string secretKey,
        WlcmWebhookParseOptions? options = null)
        where THandler : class, IWlcmWebhookHandler
    {
        ArgumentException.ThrowIfNullOrEmpty(secretKey);
        return endpoints.MapWlcmWebhook<THandler>(pattern, _ => secretKey, options);
    }

    /// <summary>
    /// Like <see cref="MapWlcmWebhook{THandler}(IEndpointRouteBuilder, string, string, WlcmWebhookParseOptions?)"/>, but
    /// reads the secret on every request, so a rotated key applies without a restart.
    /// </summary>
    /// <typeparam name="THandler">The handler, resolved from the request scope.</typeparam>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="pattern">The route pattern.</param>
    /// <param name="secretKeyProvider">Returns the current webhook <c>secret_key</c>; an empty result fails the request with 500.</param>
    /// <param name="options">Optional verification checks such as the maximum event age.</param>
    /// <returns>The endpoint convention builder; anonymous access and API-description exclusion are already applied.</returns>
    /// <exception cref="InvalidOperationException"><typeparamref name="THandler"/> is not registered in the service collection under its own type.</exception>
    public static RouteHandlerBuilder MapWlcmWebhook<THandler>(
        this IEndpointRouteBuilder endpoints,
        string pattern,
        Func<IServiceProvider, string> secretKeyProvider,
        WlcmWebhookParseOptions? options = null)
        where THandler : class, IWlcmWebhookHandler
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(secretKeyProvider);

        // Fail when the application starts, not on the first delivery: an unregistered handler would answer 500 to
        // every webhook, and WLCM gives up after a few retries.
        if (endpoints.ServiceProvider.GetService<IServiceProviderIsService>() is { } registered
            && !registered.IsService(typeof(THandler)))
        {
            throw new InvalidOperationException(
                $"The WLCM webhook handler {typeof(THandler)} is not registered. Register it under its own type, for example services.AddScoped<{typeof(THandler).Name}>().");
        }

        // The RequestDelegate overload avoids parameter binding (trimming and AOT friendly) but returns the
        // general convention builder; the contract is a RouteHandlerBuilder, so wrap it.
        var inner = endpoints.MapPost(pattern, context => HandleAsync<THandler>(context, secretKeyProvider, options));
        var builder = new RouteHandlerBuilder([inner]);
        builder.AllowAnonymous();
        builder.ExcludeFromDescription();
        return builder;
    }

    private static async Task HandleAsync<THandler>(
        HttpContext context,
        Func<IServiceProvider, string> secretKeyProvider,
        WlcmWebhookParseOptions? options)
        where THandler : class, IWlcmWebhookHandler
    {
        var services = context.RequestServices;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory);
        var ct = context.RequestAborted;

        var secret = secretKeyProvider(services);
        if (string.IsNullOrEmpty(secret))
        {
            throw new InvalidOperationException("The WLCM webhook secret key provider returned an empty value.");
        }

        var body = await ReadBodyAsync(context.Request, ct).ConfigureAwait(false);
        if (body is null)
        {
            LogRejected(logger, "BodyTooLarge");
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        WlcmWebhookEvent parsed;
        try
        {
            parsed = WlcmWebhookParser.Parse(body, secret, options, services.GetService<TimeProvider>());
        }
        catch (WlcmWebhookException ex) when (ex.Error == WlcmWebhookError.InvalidPayload)
        {
            // A genuine (verified) event this package cannot read: 500 makes WLCM retry and shows in its delivery log.
            LogInvalidPayload(logger, ex.Error.ToString());
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            return;
        }
        catch (WlcmWebhookException ex)
        {
            LogRejected(logger, ex.Error.ToString());
            context.Response.StatusCode = ex.Error == WlcmWebhookError.MalformedJson
                ? StatusCodes.Status400BadRequest
                : StatusCodes.Status401Unauthorized;
            return;
        }

        var handler = services.GetRequiredService<THandler>();
        switch (parsed)
        {
            case WlcmPaymentEvent payment:
                await handler.HandlePaymentAsync(payment, ct).ConfigureAwait(false);
                LogAccepted(logger, "payment");
                break;
            case WlcmSubscriptionEvent subscription:
                await handler.HandleSubscriptionAsync(subscription, ct).ConfigureAwait(false);
                LogAccepted(logger, "subscription");
                break;
            default:
                throw new InvalidOperationException("Unsupported WLCM webhook event type.");
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
    }

    /// <summary>Reads at most <see cref="MaxBodyBytes"/> bytes; <see langword="null"/> when the body is larger.</summary>
    private static async Task<byte[]?> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength is > MaxBodyBytes)
        {
            return null;
        }

        var buffer = new byte[MaxBodyBytes + 1];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await request.Body.ReadAsync(buffer.AsMemory(read), ct).ConfigureAwait(false);
            if (n == 0)
            {
                return buffer.AsSpan(0, read).ToArray();
            }

            read += n;
        }

        return null;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "WLCM webhook rejected: {Error}.")]
    private static partial void LogRejected(ILogger logger, string error);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "WLCM {Kind} webhook accepted.")]
    private static partial void LogAccepted(ILogger logger, string kind);

    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "WLCM webhook verified but its payload could not be read: {Error}. Answered 500 so WLCM retries.")]
    private static partial void LogInvalidPayload(ILogger logger, string error);
}
