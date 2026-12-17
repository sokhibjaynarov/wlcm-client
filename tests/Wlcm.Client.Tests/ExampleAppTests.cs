using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Wlcm.Client.Tests;

public sealed class ExampleAppTests : IDisposable
{
    private const string Secret = "test-webhook-secret";

    private readonly WebApplicationFactory<Program> _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("Wlcm:ApiKey", "test-key");
        b.UseSetting("Wlcm:ApiSecret", "test-api-secret");
        b.UseSetting("Wlcm:WebhookSecret", Secret);
    });

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task UnsignedWebhook_401()
    {
        using var client = _factory.CreateClient();
        using var body = Json("""{"order_id":15,"payment_id":7,"state":2,"amount":"1000","timestamp":1700000000000,"signature":"deadbeef"}""");

        var response = await client.PostAsync("/webhooks/wlcm", body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SignedWebhook_ShowsInReceived()
    {
        using var client = _factory.CreateClient();
        const string timestamp = "1700000000000";
        var signature = Sign($"15:7:2:{timestamp}");
        using var body = Json($$"""{"external_id":"ext-1","order_id":15,"payment_id":7,"state":2,"amount":"123456","provider":"click","timestamp":{{timestamp}},"signature":"{{signature}}"}""");

        var post = await client.PostAsync("/webhooks/wlcm", body, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);

        // A repeated delivery is stored once.
        using var again = Json($$"""{"external_id":"ext-1","order_id":15,"payment_id":7,"state":2,"amount":"123456","provider":"click","timestamp":{{timestamp}},"signature":"{{signature}}"}""");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/webhooks/wlcm", again, TestContext.Current.CancellationToken)).StatusCode);

        var received = await client.GetStringAsync("/webhooks/received", TestContext.Current.CancellationToken);

        Assert.Contains("payment", received, StringComparison.Ordinal);
        Assert.Contains("15", received, StringComparison.Ordinal);
        Assert.Contains("7", received, StringComparison.Ordinal);
        Assert.DoesNotContain("123456", received, StringComparison.Ordinal);
        Assert.DoesNotContain("amount", received, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, System.Text.Json.JsonDocument.Parse(received).RootElement.GetArrayLength());
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static string Sign(string message) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(message)));
}
