using System.Net;
using System.Reflection;
using Microsoft.Extensions.Logging.Testing;
using Wlcm.Client.Tests.Support;
using Wlcm.Subscriptions;
using Xunit;

namespace Wlcm.Client.Tests;

public class PrivacyTests
{
    private static readonly string[] ForbiddenNames = ["CardNumber", "ExpireDate", "Otp", "Cvv"];

    [Fact]
    public void PublicApi_HasNoRawCardFields()
    {
        var offenders = new List<string>();
        foreach (var type in typeof(IWlcmClient).Assembly.GetExportedTypes())
        {
            var names = type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static).Select(p => p.Name)
                .Concat(type.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.Name ?? string.Empty))
                .Concat(type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .SelectMany(m => m.GetParameters()).Select(p => p.Name ?? string.Empty));
            offenders.AddRange(names
                .Where(n => ForbiddenNames.Any(f => string.Equals(f, n, StringComparison.OrdinalIgnoreCase)))
                .Select(n => $"{type.FullName}.{n}"));
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void SubscriptionEvent_ToString_HidesCardAndPayer()
    {
#pragma warning disable WLCM0001 // The subscription webhook amount is experimental; the test only fills it.
        var e = new WlcmSubscriptionEvent(
            WlcmSubscriptionEventType.Charged, "sub-ord-9", "payer-secret-ish", 5, 91, "cid-secret-ish", UzsAmount.FromSom(49_000), "success", 1766000000127);
#pragma warning restore WLCM0001
        var text = e.ToString();
        Assert.DoesNotContain("cid-secret-ish", text, StringComparison.Ordinal);
        Assert.DoesNotContain("payer-secret-ish", text, StringComparison.Ordinal);
        Assert.Contains("subscription.charged", text, StringComparison.Ordinal);
        Assert.Contains("sub-ord-9", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Charge_IdsNeverInLogsOrExceptions()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.BadRequest, """{"detail":"bad","code":"bad_request"}""");
        var logger = new FakeLogger();
        var client = TestClients.Create(h, logger: logger);

        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => client.Subscriptions.ChargeAsync(
            9, new ChargeRequest(UzsAmount.FromSom(99_000), "cid-secret-ish", "inv-43"), TestContext.Current.CancellationToken));

        var all = ex.ToString() + string.Join("\n", logger.Collector.GetSnapshot().Select(r => r.Message + r.Exception));
        Assert.DoesNotContain("cid-secret-ish", all);
        Assert.DoesNotContain("99000", all);
        Assert.DoesNotContain("external_order_id", all);
    }
}
