using Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace Wlcm.Client.SandboxTests;

/// <summary>
/// Builds a client for the real WLCM sandbox through <c>AddWlcm</c>. Credentials come only from the
/// <c>WLCM_SANDBOX_API_KEY</c> and <c>WLCM_SANDBOX_API_SECRET</c> environment variables and are never printed.
/// </summary>
public sealed class SandboxFixture : IDisposable
{
    private static long _counter;

    private readonly ServiceProvider? _provider;

    public SandboxFixture()
    {
        var key = Environment.GetEnvironmentVariable("WLCM_SANDBOX_API_KEY");
        var secret = Environment.GetEnvironmentVariable("WLCM_SANDBOX_API_SECRET");
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(secret))
        {
            return;
        }

        var services = new ServiceCollection();
        services.AddWlcm(o =>
        {
            o.Environment = WlcmEnvironment.Sandbox;
            o.ApiKey = key;
            o.ApiSecret = secret;
        });
        _provider = services.BuildServiceProvider();
    }

    /// <summary>Skips the calling test when the sandbox credentials are not set.</summary>
    public IWlcmClient Client
    {
        get
        {
            if (_provider is null)
            {
                Assert.Skip("WLCM sandbox credentials are not set");
            }

            return _provider.GetRequiredService<IWlcmClient>();
        }
    }

    /// <summary>A unique external id: <c>sbx-&lt;unix ms&gt;-&lt;n&gt;</c>.</summary>
    public static string NewExternalId() =>
        $"sbx-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Interlocked.Increment(ref _counter)}";

    public void Dispose() => _provider?.Dispose();
}
