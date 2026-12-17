using Xunit;
using Wlcm.Checkout;
using Wlcm.Orders;
using Wlcm.Subscriptions;
using Wlcm.Webhooks;

namespace Wlcm.Client.SandboxTests;

/// <summary>
/// Opt-in checks against the real WLCM sandbox. Without the credential environment variables every test is skipped.
/// </summary>
public sealed class SandboxTests(SandboxFixture fixture) : IClassFixture<SandboxFixture>
{
    private static readonly Uri ReturnUrl = new("https://example.com/return");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<WlcmOrder> CreateOrderAsync(IWlcmClient client, UzsAmount amount, string? externalId = null) =>
        await client.Orders.CreateAsync(
            new CreateOrderRequest(externalId ?? SandboxFixture.NewExternalId(), amount, ReturnUrl, "Sandbox test"),
            Ct);

    private static async Task TryCancelOrderAsync(IWlcmClient client, long orderId)
    {
        try
        {
            await client.Orders.CancelAsync(orderId, CancellationToken.None);
        }
        catch (Exception)
        {
            // Cleanup only.
        }
    }

    [Fact]
    public async Task GetMe_ReturnsActivePartner()
    {
        var client = fixture.Client;

        var me = await client.Partner.GetMeAsync(Ct);

        Assert.True(me.Id > 0);
        Assert.True(me.IsActive);
    }

    [Fact]
    public async Task Order_Create_Status_Link_Cancel()
    {
        var client = fixture.Client;
        var order = await CreateOrderAsync(client, UzsAmount.FromSom(500));
        try
        {
            Assert.True(order.OrderId > 0);

            var status = await client.Orders.GetStatusAsync(order.OrderId, Ct);
            Assert.Equal(WlcmOrderStatus.Pending, status.Status);
            Assert.True(status.IsPending);

            var click = await client.Orders.GenerateLinkAsync(order.OrderId, WlcmProvider.Click, ReturnUrl, Ct);
            Assert.True(click.CheckoutUrl.IsAbsoluteUri);

            var payme = await client.Orders.GenerateLinkAsync(order.OrderId, WlcmProvider.Payme, ReturnUrl, Ct);
            Assert.True(payme.CheckoutUrl.IsAbsoluteUri);

            Assert.True(await client.Orders.CancelAsync(order.OrderId, Ct));

            var after = await client.Orders.GetStatusAsync(order.OrderId, Ct);
            Assert.True(after.IsCancelled);
            Assert.Equal(WlcmOrderStatus.Cancelled, after.Status);
        }
        finally
        {
            await TryCancelOrderAsync(client, order.OrderId);
        }
    }

    [Fact]
    public async Task Order_StatusAmount_MatchesCreate()
    {
        var client = fixture.Client;
        var order = await CreateOrderAsync(client, UzsAmount.FromSom(500));
        try
        {
            var status = await client.Orders.GetStatusAsync(order.OrderId, Ct);

            Assert.Equal(50000, status.Amount.Tiyin);
        }
        finally
        {
            await TryCancelOrderAsync(client, order.OrderId);
        }
    }

    [Fact]
    public async Task Order_DuplicateExternalId_IsConflict()
    {
        var client = fixture.Client;
        var externalId = SandboxFixture.NewExternalId();
        var first = await CreateOrderAsync(client, UzsAmount.FromSom(500), externalId);
        try
        {
            Assert.True(await client.Orders.CancelAsync(first.OrderId, Ct));

            var ex = await Assert.ThrowsAsync<WlcmApiException>(
                () => CreateOrderAsync(client, UzsAmount.FromSom(500), externalId));

            Assert.Equal(System.Net.HttpStatusCode.Conflict, ex.StatusCode);
            Assert.Equal("conflict", ex.ErrorCode);
        }
        finally
        {
            await TryCancelOrderAsync(client, first.OrderId);
        }
    }

    [Fact]
    public async Task Checkout_Click_ReturnsUrl_ThenCancel()
    {
        var client = fixture.Client;
        var checkout = await client.Checkout.CreateAsync(
            new CreateCheckoutRequest(UzsAmount.FromSom(500), ReturnUrl, WlcmProvider.Click, SandboxFixture.NewExternalId()),
            Ct);
        try
        {
            Assert.True(checkout.OrderId > 0);
            Assert.NotNull(checkout.CheckoutUrl);
            Assert.True(checkout.CheckoutUrl.IsAbsoluteUri);

            // Pins the checkout amount unit: 500 so'm was sent as 50000 tiyin and must read back as 500 so'm.
            var status = await client.Orders.GetStatusAsync(checkout.OrderId, Ct);
            Assert.Equal(50000, status.Amount.Tiyin);

            Assert.True(await client.Orders.CancelAsync(checkout.OrderId, Ct));
        }
        finally
        {
            await TryCancelOrderAsync(client, checkout.OrderId);
        }
    }

    [Fact]
    public async Task Providers_ListReadsForOwnPartner()
    {
        // The sandbox partner answers with an empty list ("providers": []) while Click and Payme
        // links and checkout still work, so the list's contents are partner settings, not a gate.
        var client = fixture.Client;
        var me = await client.Partner.GetMeAsync(Ct);

        var providers = await client.Orders.GetPaymentProvidersAsync(me.Id, Ct);

        Assert.Equal(me.Id, providers.PartnerId);
        Assert.NotNull(providers.Providers);
        Assert.All(providers.Providers, p => Assert.False(string.IsNullOrWhiteSpace(p.Label)));
    }

    [Fact]
    public async Task Webhook_Create_List_Disable_Deliveries_Delete()
    {
        var client = fixture.Client;
        var url = new Uri("https://example.com/wlcm-sbx");
        var webhook = await client.Webhooks.CreateAsync(url, WlcmWebhookSecret.Generate(), Ct);
        try
        {
            Assert.True(webhook.Id > 0);

            var list = await client.Webhooks.ListAsync(Ct);
            Assert.Contains(list, w => w.Id == webhook.Id);

            var updated = await client.Webhooks.UpdateAsync(webhook.Id, new UpdateWebhookRequest(IsActive: false), Ct);
            Assert.False(updated.IsActive);

            var deliveries = await client.Webhooks.GetDeliveriesAsync(webhook.Id, ct: Ct);
            Assert.NotNull(deliveries.Results);
        }
        finally
        {
            try
            {
                await client.Webhooks.DeleteAsync(webhook.Id, CancellationToken.None);
            }
            catch (Exception)
            {
                // Cleanup only.
            }
        }
    }

    [Fact]
    public async Task Subscription_Create_Get_Cancel()
    {
        var client = fixture.Client;
        var created = await client.Subscriptions.CreateAsync(
            new CreateSubscriptionRequest(SandboxFixture.NewExternalId(), "sbx-user", UzsAmount.FromSom(500), ReturnUrl),
            Ct);
        try
        {
            Assert.True(created.Id > 0);

            var fetched = await client.Subscriptions.GetAsync(created.Id, Ct);
            Assert.Equal(created.Id, fetched.Id);

            var cancelled = await client.Subscriptions.CancelAsync(created.Id, Ct);
            Assert.Equal(WlcmSubscriptionStatus.Cancelled, cancelled.Status);
        }
        finally
        {
            try
            {
                await client.Subscriptions.CancelAsync(created.Id, CancellationToken.None);
            }
            catch (Exception)
            {
                // Cleanup only.
            }
        }
    }
}
