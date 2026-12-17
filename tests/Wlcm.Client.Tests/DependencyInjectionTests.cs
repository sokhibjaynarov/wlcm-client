using System.Net;
using Microsoft.Extensions.Configuration;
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

    /// <summary>An in-memory configuration provider whose values change and raise a reload, like a reloaded file.</summary>
    private sealed class ReloadableProvider : ConfigurationProvider, IConfigurationSource
    {
        public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

        public void SetAndReload(string key, string value)
        {
            Set(key, value);
            OnReload();
        }
    }

    [Fact]
    public async Task AddWlcm_ConfigurationReload_UsesNewKeyNextRequest()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        var provider = new ReloadableProvider();
        provider.Set("Wlcm:ApiKey", "k1");
        provider.Set("Wlcm:ApiSecret", "s1");
        var configuration = new ConfigurationBuilder().Add(provider).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWlcm(configuration.GetSection("Wlcm")).ConfigurePrimaryHttpMessageHandler(() => h);
        await using var sp = services.BuildServiceProvider();
        var client = sp.GetRequiredService<IWlcmClient>();

        await client.Partner.GetMeAsync(TestContext.Current.CancellationToken);
        provider.SetAndReload("Wlcm:ApiKey", "k2");
        await client.Partner.GetMeAsync(TestContext.Current.CancellationToken);

        Assert.Equal("k1", h.Requests[0].Headers["X-API-Key"]);
        Assert.Equal("k2", h.Requests[1].Headers["X-API-Key"]);
    }

    [Fact]
    public async Task AddWlcm_Configuration_ReadsEveryKey()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Wlcm:Environment"] = "production",
            ["Wlcm:ApiKey"] = "cfg-key",
            ["Wlcm:ApiSecret"] = "cfg-secret",
            ["Wlcm:BaseAddress"] = "https://proxy.example.uz/",
            ["Wlcm:Timeout"] = "00:00:12",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWlcm(configuration.GetSection("Wlcm")).ConfigurePrimaryHttpMessageHandler(() => h);
        await using var sp = services.BuildServiceProvider();

        var options = sp.GetRequiredService<IOptionsMonitor<WlcmOptions>>().CurrentValue;
        Assert.Equal(WlcmEnvironment.Production, options.Environment);
        Assert.Equal("cfg-key", options.ApiKey);
        Assert.Equal("cfg-secret", options.ApiSecret);
        Assert.Equal(new Uri("https://proxy.example.uz/"), options.BaseAddress);
        Assert.Equal(TimeSpan.FromSeconds(12), options.Timeout);

        await sp.GetRequiredService<IWlcmClient>().Partner.GetMeAsync(TestContext.Current.CancellationToken);
        Assert.Equal("https://proxy.example.uz/api/v1/partners/me", h.Requests[0].Uri.ToString());
        Assert.Equal("cfg-key", h.Requests[0].Headers["X-API-Key"]);
    }

    [Fact]
    public async Task AddWlcm_Configuration_EmptySection_UsesDefaults()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddWlcm(configuration.GetSection("Wlcm"));
        await using var sp = services.BuildServiceProvider();

        var options = sp.GetRequiredService<IOptionsMonitor<WlcmOptions>>().CurrentValue;
        Assert.Equal(WlcmEnvironment.Sandbox, options.Environment);
        Assert.Equal("", options.ApiKey);
        Assert.Null(options.BaseAddress);
        Assert.Equal(TimeSpan.FromSeconds(30), options.Timeout);
    }

    [Theory]
    [InlineData("Environment", "Staging-VALUE")]
    [InlineData("Environment", "1")]
    [InlineData("Environment", "Sandbox,Production")]
    [InlineData("BaseAddress", "not a uri VALUE")]
    [InlineData("BaseAddress", "http://VALUE.wlcm.uz/")]
    [InlineData("Timeout", "VALUE")]
    [InlineData("Timeout", "-00:00:01")]
    [InlineData("Timeout", "30")]
    [InlineData("Timeout", "00:05")]
    [InlineData("Timeout", "1.00:00:00")]
    [InlineData("BaseAddress", "https://gw.example.uz/VALUE/")]
    [InlineData("BaseAddress", "https://gw.example.uz/?VALUE=1")]
    [InlineData("ApiKey", "k VALUE")]
    [InlineData("ApiSecret", "s\tVALUE")]
    [InlineData("ApiSecret", "")]
    public async Task AddWlcm_Configuration_InvalidValue_FailsOnStart(string key, string value)
    {
        var values = new Dictionary<string, string?> { ["Wlcm:ApiKey"] = "k", ["Wlcm:ApiSecret"] = "s", [$"Wlcm:{key}"] = value };
        using var host = new HostBuilder()
            .ConfigureAppConfiguration(c => c.AddInMemoryCollection(values))
            .ConfigureServices((context, s) => s.AddWlcm(context.Configuration.GetSection("Wlcm")))
            .Build();
        var ex = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
        Assert.Contains(key == "ApiSecret" ? "ApiKey" : key, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("VALUE", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddWlcm_Configuration_TrimsKeyAndSecret()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Wlcm:ApiKey"] = " cfg-key\n",
            ["Wlcm:ApiSecret"] = "cfg-secret\r\n",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWlcm(configuration.GetSection("Wlcm")).ConfigurePrimaryHttpMessageHandler(() => h);
        await using var sp = services.BuildServiceProvider();

        await sp.GetRequiredService<IWlcmClient>().Partner.GetMeAsync(TestContext.Current.CancellationToken);

        Assert.Equal("cfg-key", h.Requests[0].Headers["X-API-Key"]);
        Assert.Equal("cfg-secret", sp.GetRequiredService<IOptionsMonitor<WlcmOptions>>().CurrentValue.ApiSecret);
    }

    [Theory]
    [InlineData("k\n", "s")]
    [InlineData("k", "s ")]
    [InlineData("kalité", "s")]
    public async Task AddWlcm_KeyOrSecretNotPlainToken_FailsOnStart(string key, string secret)
    {
        using var host = new HostBuilder()
            .ConfigureServices(s => s.AddWlcm(o => { o.ApiKey = key; o.ApiSecret = secret; }))
            .Build();
        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AddWlcm_TimeoutAboveTenMinutes_FailsOnStart()
    {
        using var host = new HostBuilder()
            .ConfigureServices(s => s.AddWlcm(o =>
            {
                o.ApiKey = "k";
                o.ApiSecret = "s";
                o.Timeout = TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1);
            }))
            .Build();
        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AddWlcm_TimeoutOfTenMinutes_Starts()
    {
        using var host = new HostBuilder()
            .ConfigureServices(s => s.AddWlcm(o =>
            {
                o.ApiKey = "k";
                o.ApiSecret = "s";
                o.Timeout = TimeSpan.FromMinutes(10);
            }))
            .Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    private static HttpMessageHandler PrimaryHandlerOf(IServiceProvider sp)
    {
        var handler = sp.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler("Wlcm");
        while (handler is DelegatingHandler { InnerHandler: { } inner })
        {
            handler = inner;
        }

        return handler;
    }

    [Fact]
    public async Task AddWlcm_DefaultPrimaryHandler_DoesNotFollowRedirects()
    {
        var services = new ServiceCollection();
        services.AddWlcm(o => { o.ApiKey = "k"; o.ApiSecret = "s"; });
        await using var sp = services.BuildServiceProvider();

        var primary = PrimaryHandlerOf(sp);

        Assert.False(primary switch
        {
            SocketsHttpHandler sockets => sockets.AllowAutoRedirect,
            HttpClientHandler client => client.AllowAutoRedirect,
            _ => throw new Xunit.Sdk.XunitException($"Unexpected primary handler {primary.GetType()}"),
        });
    }

    [Fact]
    public async Task AddWlcm_ReplacedSocketsHandler_DoesNotFollowRedirects()
    {
        var services = new ServiceCollection();
        services.AddWlcm(o => { o.ApiKey = "k"; o.ApiSecret = "s"; })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = true });
        await using var sp = services.BuildServiceProvider();

        Assert.False(Assert.IsType<SocketsHttpHandler>(PrimaryHandlerOf(sp)).AllowAutoRedirect);
    }

    [Fact]
    public async Task AddWlcm_ReplacedHttpClientHandler_DoesNotFollowRedirects()
    {
        var services = new ServiceCollection();
        services.AddWlcm(o => { o.ApiKey = "k"; o.ApiSecret = "s"; })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = true });
        await using var sp = services.BuildServiceProvider();

        Assert.False(Assert.IsType<HttpClientHandler>(PrimaryHandlerOf(sp)).AllowAutoRedirect);
    }

    [Fact]
    public async Task AddWlcm_CalledTwice_StillSendsAPost()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":5,"canceled":true}""");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWlcm(o => { o.ApiKey = "k1"; o.ApiSecret = "s1"; });
        services.AddWlcm(o => { o.ApiKey = "k1"; o.ApiSecret = "s1"; }).ConfigurePrimaryHttpMessageHandler(() => h);
        await using var sp = services.BuildServiceProvider();

        Assert.True(await sp.GetRequiredService<IWlcmClient>().Orders.CancelAsync(5, TestContext.Current.CancellationToken));
        Assert.Single(h.Requests);
    }

    [Theory]
    [InlineData("tenant-key\n", "tenant-secret")]
    [InlineData("tenant-key", " tenant-secret")]
    public async Task Factory_Create_KeyOrSecretNotPlainToken_Throws(string key, string secret)
    {
        await using var sp = Build(new FakeHttpHandler(), _ => { });
        Assert.Throws<ArgumentException>(() => sp.GetRequiredService<IWlcmClientFactory>().Create(new WlcmCredentials(key, secret)));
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
