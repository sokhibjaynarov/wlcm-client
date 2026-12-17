using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Wlcm.Client.Tests.Support;
using Xunit;

namespace Wlcm.Client.Tests;

public class DependencyInjectionTests
{
    private const string PartnerJson = """{"id":3,"name":"Preppa","status":"1","is_active":true}""";

    private static ServiceProvider Build(FakeHttpHandler h, Action<WlcmOptions> configure)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWlcm(configure).ConfigurePrimaryHttpMessageHandler(() => h);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task AddWlcm_InvalidBaseAddress_FailsOnStart()
    {
        using var host = new HostBuilder()
            .ConfigureServices(s => s.AddWlcm(o =>
            {
                o.ApiKey = "k";
                o.ApiSecret = "s";
                o.BaseAddress = new Uri("http://apidev.wlcm.uz/");
            }))
            .Build();
        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("k", "")]
    [InlineData("", "s")]
    public async Task AddWlcm_HalfCredentials_FailOnStart(string key, string secret)
    {
        using var host = new HostBuilder()
            .ConfigureServices(s => s.AddWlcm(o => { o.ApiKey = key; o.ApiSecret = secret; }))
            .Build();
        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AddWlcm_ValidOptions_StartsAndUsesEnvironmentAddress()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        await using var sp = Build(h, o => { o.ApiKey = "k1"; o.ApiSecret = "s1"; });
        await sp.GetRequiredService<IWlcmClient>().Partner.GetMeAsync(TestContext.Current.CancellationToken);
        Assert.Equal("https://apidev.wlcm.uz/api/v1/partners/me", h.Requests[0].Uri.ToString());

        await using var prod = Build(h, o => { o.ApiKey = "k1"; o.ApiSecret = "s1"; o.Environment = WlcmEnvironment.Production; });
        await prod.GetRequiredService<IWlcmClient>().Partner.GetMeAsync(TestContext.Current.CancellationToken);
        Assert.Equal("https://api.wlcm.uz/api/v1/partners/me", h.Requests[1].Uri.ToString());
    }

    [Fact]
    public async Task AddWlcm_KeyRotation_UsesNewKeyNextRequest()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        var key = "k1";
        await using var sp = Build(h, o => { o.ApiKey = key; o.ApiSecret = "s1"; });
        var client = sp.GetRequiredService<IWlcmClient>();

        await client.Partner.GetMeAsync(TestContext.Current.CancellationToken);
        key = "k2";
        sp.GetRequiredService<IOptionsMonitorCache<WlcmOptions>>().Clear();
        await client.Partner.GetMeAsync(TestContext.Current.CancellationToken);

        Assert.Equal("k1", h.Requests[0].Headers["X-API-Key"]);
        Assert.Equal("k2", h.Requests[1].Headers["X-API-Key"]);
    }

    [Fact]
    public async Task Factory_Create_UsesGivenCredentials()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        await using var sp = Build(h, _ => { });
        var client = sp.GetRequiredService<IWlcmClientFactory>().Create(new WlcmCredentials("tenant-key", "tenant-secret"));
        await client.Partner.GetMeAsync(TestContext.Current.CancellationToken);
        Assert.Equal("tenant-key", h.Requests[0].Headers["X-API-Key"]);
    }

    [Fact]
    public async Task Factory_Create_EmptyCredentials_Throws()
    {
        await using var sp = Build(new FakeHttpHandler(), _ => { });
        Assert.Throws<ArgumentException>(() => sp.GetRequiredService<IWlcmClientFactory>().Create(new WlcmCredentials("", "")));
    }

    [Fact]
    public async Task AddWlcm_EmptyCredentials_ThrowsOnRequest()
    {
        await using var sp = Build(new FakeHttpHandler(), _ => { });
        var client = sp.GetRequiredService<IWlcmClient>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Partner.GetMeAsync(TestContext.Current.CancellationToken));
    }
}
