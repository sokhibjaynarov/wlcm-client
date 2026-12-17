using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Testing;
using Wlcm.AspNetCore;
using Xunit;

namespace Wlcm.Client.Tests;

public class WebhookEndpointTests
{
    private const string Secret = "whsec-endpoint-test";

    private sealed class RecordingHandler : IWlcmWebhookHandler
    {
        public int Payments;
        public int Subscriptions;
        public bool Throw;

        public Task HandlePaymentAsync(WlcmPaymentEvent e, CancellationToken ct)
        {
            Payments++;
            return Throw ? throw new InvalidOperationException("boom") : Task.CompletedTask;
        }

        public Task HandleSubscriptionAsync(WlcmSubscriptionEvent e, CancellationToken ct)
        {
            Subscriptions++;
            return Task.CompletedTask;
        }
    }

    private sealed class TestAuthHandler(
        Microsoft.Extensions.Options.IOptionsMonitor<AuthenticationSchemeOptions> options,
        Microsoft.Extensions.Logging.ILoggerFactory logger,
        System.Text.Encodings.Web.UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
    }

    private static string Hmac(string secret, string message) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(message)));

    private static string PaymentBody(string secret = Secret)
    {
        const long timestamp = 1766000000123;
        return $$"""{"order_id":15,"payment_id":77,"state":2,"amount":"990.00","external_id":"inv-15","provider":"click","timestamp":{{timestamp}},"signature":"{{Hmac(secret, $"15:77:2:{timestamp}")}}"}""";
    }

    private static string SubscriptionBody()
    {
        const long timestamp = 1766000000127;
        return $$"""{"event":"subscription.charged","external_order_id":"sub-ord-9","timestamp":{{timestamp}},"external_user_id":"u-1","subscription_id":5,"payment_id":91,"card_id":"card-1","amount":"49000.00","status":"success","signature":"{{Hmac(Secret, $"sub-ord-9:subscription.charged:{timestamp}")}}"}""";
    }

    private static async Task<(WebApplication App, HttpClient Client, RecordingHandler Handler)> StartAsync(
        Action<WebApplication>? map = null, Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var handler = new RecordingHandler();
        builder.Services.AddSingleton(handler);
        configure?.Invoke(builder.Services);
        var app = builder.Build();
        if (map is null)
        {
            app.MapWlcmWebhook<RecordingHandler>("/wlcm/webhook", Secret);
        }
        else
        {
            map(app);
        }

        await app.StartAsync(TestContext.Current.CancellationToken);
        return (app, app.GetTestClient(), handler);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    [Fact]
    public async Task ValidPayment_200_HandlerCalledOnce()
    {
        var (app, client, handler) = await StartAsync();
        await using var _ = app;
        var response = await client.PostAsync("/wlcm/webhook", Json(PaymentBody()), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, handler.Payments);
        Assert.Equal(0, handler.Subscriptions);
    }

    [Fact]
    public async Task ValidSubscription_200_SubscriptionHandlerCalled()
    {
        var (app, client, handler) = await StartAsync();
        await using var _ = app;
        var response = await client.PostAsync("/wlcm/webhook", Json(SubscriptionBody()), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, handler.Subscriptions);
        Assert.Equal(0, handler.Payments);
    }

    [Fact]
    public async Task BadSignature_401_HandlerNotCalled()
    {
        var (app, client, handler) = await StartAsync();
        await using var _ = app;
        var response = await client.PostAsync("/wlcm/webhook", Json(PaymentBody("another-secret")), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, handler.Payments);
    }

    [Fact]
    public async Task NotJson_400()
    {
        var (app, client, handler) = await StartAsync();
        await using var _ = app;
        var response = await client.PostAsync("/wlcm/webhook", Json("not json"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, handler.Payments);
    }

    [Fact]
    public async Task SignedButUnreadablePayload_500_HandlerNotCalled()
    {
        const long timestamp = 1766000000123;
        var body = $$"""{"order_id":"abc","payment_id":77,"state":2,"amount":"990.00","timestamp":{{timestamp}},"signature":"{{Hmac(Secret, $"abc:77:2:{timestamp}")}}"}""";
        var (app, client, handler) = await StartAsync(configure: s => s.AddFakeLogging());
        await using var _ = app;
        var response = await client.PostAsync("/wlcm/webhook", Json(body), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(0, handler.Payments);

        var records = app.Services.GetFakeLogCollector().GetSnapshot().Where(r => r.Category == "Wlcm.AspNetCore.Webhook").ToList();
        var record = Assert.Single(records);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Error, record.Level);
        Assert.Contains(nameof(WlcmWebhookError.InvalidPayload), record.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("abc", record.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("990", record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Oversized_413()
    {
        var (app, client, handler) = await StartAsync();
        await using var _ = app;
        var big = new string('a', 65537);
        var response = await client.PostAsync("/wlcm/webhook", Json(big), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(0, handler.Payments);
    }

    [Fact]
    public async Task Oversized_Chunked_413()
    {
        var (app, client, _) = await StartAsync();
        await using var _ = app;
        var request = new HttpRequestMessage(HttpMethod.Post, "/wlcm/webhook")
        {
            Content = new StreamContent(new MemoryStream(new byte[65537])),
        };
        request.Headers.TransferEncodingChunked = true;
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task HandlerThrows_500()
    {
        var (app, client, handler) = await StartAsync(map: a =>
        {
            // The test server rethrows unhandled exceptions; a real host's error handling turns them into 500.
            a.Use(async (context, next) =>
            {
                try
                {
                    await next(context);
                }
                catch (InvalidOperationException)
                {
                    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                }
            });
            a.MapWlcmWebhook<RecordingHandler>("/wlcm/webhook", Secret);
        });
        await using var _ = app;
        handler.Throw = true;
        var response = await client.PostAsync("/wlcm/webhook", Json(PaymentBody()), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task Get_405()
    {
        var (app, client, _) = await StartAsync();
        await using var _ = app;
        var response = await client.GetAsync("/wlcm/webhook", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task WorksUnderFallbackAuthPolicy()
    {
        var (app, client, handler) = await StartAsync(
            map: a =>
            {
                a.UseAuthentication();
                a.UseAuthorization();
                a.MapWlcmWebhook<RecordingHandler>("/wlcm/webhook", Secret);
            },
            configure: s =>
            {
                s.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("test", null);
                s.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
            });
        await using var _ = app;
        var response = await client.PostAsync("/wlcm/webhook", Json(PaymentBody()), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, handler.Payments);
    }

    [Fact]
    public async Task SecretProvider_ResolvedPerRequest()
    {
        var current = "first-secret";
        var (app, client, handler) = await StartAsync(
            map: a => a.MapWlcmWebhook<RecordingHandler>("/wlcm/webhook", _ => current));
        await using var _ = app;
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/wlcm/webhook", Json(PaymentBody("first-secret")), ct)).StatusCode);
        current = "second-secret";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/wlcm/webhook", Json(PaymentBody("first-secret")), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/wlcm/webhook", Json(PaymentBody("second-secret")), ct)).StatusCode);
        Assert.Equal(2, handler.Payments);
    }

    [Fact]
    public void HandlerNotRegistered_ThrowsAtMapTime()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        var ex = Assert.Throws<InvalidOperationException>(() => app.MapWlcmWebhook<RecordingHandler>("/w", Secret));
        Assert.Contains(nameof(RecordingHandler), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HandlerRegisteredOnlyAsTheInterface_ThrowsAtMapTime()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddScoped<IWlcmWebhookHandler, RecordingHandler>();
        var app = builder.Build();
        Assert.Throws<InvalidOperationException>(() => app.MapWlcmWebhook<RecordingHandler>("/w", _ => Secret));
    }

    [Fact]
    public void EmptySecret_ThrowsAtMapTime()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        Assert.Throws<ArgumentException>(() => app.MapWlcmWebhook<RecordingHandler>("/w", ""));
    }
}
