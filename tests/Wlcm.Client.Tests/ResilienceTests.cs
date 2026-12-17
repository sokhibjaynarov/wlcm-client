using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Wlcm.Client.Tests.Support;
using Wlcm.Subscriptions;
using Xunit;

namespace Wlcm.Client.Tests;

/// <summary>
/// The client behind the real <c>Microsoft.Extensions.Http.Resilience</c> handler: what an application gets when it
/// follows the README, or when its host adds a resilience handler to every <see cref="HttpClient"/>.
/// </summary>
public class ResilienceTests
{
    private const string SubscriptionJson =
        """{"id":9,"partner_id":3,"external_order_id":"sub-1","external_user_id":"cook-7","amount":99000,"status":"active","created_at":"2026-12-17T10:00:00Z"}""";

    private const string PartnerJson = """{"id":3,"name":"Preppa","status":"1","is_active":true}""";

    private static void Fast(HttpStandardResilienceOptions options)
    {
        options.Retry.Delay = TimeSpan.FromMilliseconds(1);
        options.Retry.UseJitter = false;
    }

    private static ServiceProvider Build(FakeHttpHandler h, Action<IServiceCollection, IHttpClientBuilder> configure)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var builder = services.AddWlcm(o => { o.ApiKey = "k1"; o.ApiSecret = "s1"; });
        builder.ConfigurePrimaryHttpMessageHandler(() => h);
        configure(services, builder);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task ReadmeResilienceHandler_AttemptTimeoutOnPost_IsWlcmApiException_OutcomeUnknown()
    {
        var h = new FakeHttpHandler();
        h.EnqueueNoAnswer();
        await using var sp = Build(h, (_, builder) => builder.AddStandardResilienceHandler(o =>
        {
            o.Retry.DisableForUnsafeHttpMethods();
            o.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(100);
        }));

        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => sp.GetRequiredService<IWlcmClient>().Subscriptions.ChargeAsync(
            9, new ChargeRequest(UzsAmount.FromSom(99_000), "cid-123", "inv-43"), TestContext.Current.CancellationToken));

        Assert.True(ex.OutcomeUnknown);
        Assert.Null(ex.StatusCode);
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task RetryHandlerAddedAfterAddWlcm_NeverSendsAPostTwice()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.BadGateway);
        h.Enqueue(HttpStatusCode.OK, SubscriptionJson);
        await using var sp = Build(h, (_, builder) => builder.AddStandardResilienceHandler(Fast));

        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            sp.GetRequiredService<IWlcmClient>().Subscriptions.ActivateAsync(9, TestContext.Current.CancellationToken));

        Assert.True(ex.OutcomeUnknown);
        Assert.Contains("DisableForUnsafeHttpMethods", Assert.IsType<InvalidOperationException>(ex.InnerException).Message, StringComparison.Ordinal);
        Assert.Single(h.Requests);
    }

    /// <summary>A home-made retry: it sends a new message with the same headers, so the original's options are gone.</summary>
    private sealed class RebuildAndRetryHandler : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var first = await base.SendAsync(request, cancellationToken);
            if (first.IsSuccessStatusCode)
            {
                return first;
            }

            first.Dispose();
            var again = new HttpRequestMessage(request.Method, request.RequestUri);
            foreach (var header in request.Headers)
            {
                again.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            return await base.SendAsync(again, cancellationToken);
        }
    }

    [Fact]
    public async Task RetryHandlerThatBuildsANewRequest_NeverSendsAPostTwice()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.BadGateway);
        h.Enqueue(HttpStatusCode.OK, SubscriptionJson);
        await using var sp = Build(h, (_, builder) => builder.AddHttpMessageHandler(() => new RebuildAndRetryHandler()));

        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            sp.GetRequiredService<IWlcmClient>().Subscriptions.ActivateAsync(9, TestContext.Current.CancellationToken));

        Assert.True(ex.OutcomeUnknown);
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task RetryHandlerFromHttpClientDefaults_NeverSendsAPostTwice()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.BadGateway);
        h.Enqueue(HttpStatusCode.OK, SubscriptionJson);
        await using var sp = Build(h, (services, _) =>
            services.ConfigureHttpClientDefaults(defaults => defaults.AddStandardResilienceHandler(Fast)));

        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            sp.GetRequiredService<IWlcmClient>().Subscriptions.ActivateAsync(9, TestContext.Current.CancellationToken));

        Assert.True(ex.OutcomeUnknown);
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task RetryHandler_StillRetriesAGet()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.BadGateway);
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        await using var sp = Build(h, (_, builder) => builder.AddStandardResilienceHandler(Fast));

        var partner = await sp.GetRequiredService<IWlcmClient>().Partner.GetMeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, partner.Id);
        Assert.Equal(2, h.Requests.Count);
    }
}
