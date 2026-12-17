using System.Net;
using System.Text;
using Wlcm.Client.Tests.Support;
using Wlcm.Subscriptions;
using Xunit;

namespace Wlcm.Client.Tests;

public class SubscriptionsTests
{
    private const string SubscriptionJson =
        """{"id":9,"partner_id":3,"external_order_id":"sub-1","external_user_id":"cook-7","amount":99000,"status":"pending","created_at":"2026-12-17T10:00:00Z","last_payment_id":null,"extra":1}""";

    private static string Body(RecordedRequest r) => Encoding.UTF8.GetString(r.Body);

    [Fact]
    public async Task Charge_SendsWholeSom()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"subscription_id":9,"payment_id":77,"amount":99000,"status":"success"}""");
        var charge = await TestClients.Create(h).Subscriptions.ChargeAsync(
            9, new ChargeRequest(UzsAmount.FromSom(99_000), "cid-123", "inv-43"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, h.Requests[0].Method);
        Assert.Equal("/api/v1/subscriptions/9/charge", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("""{"amount":99000,"card_id":"cid-123","external_order_id":"inv-43"}""", Body(h.Requests[0]));
        Assert.True(charge.Succeeded);
        Assert.Equal(77, charge.PaymentId);
    }

    [Fact]
    public async Task Charge_StringAmount_Parses()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"subscription_id":9,"payment_id":77,"amount":"99000.00","status":"success"}""");
        var charge = await TestClients.Create(h).Subscriptions.ChargeAsync(
            9, new ChargeRequest(UzsAmount.FromSom(99_000), "cid-123", "inv-43"), TestContext.Current.CancellationToken);

        Assert.True(charge.Succeeded);
        Assert.Equal(99_000, charge.Amount.ToWholeSom());
    }

    [Fact]
    public async Task Charge_FractionalSom_Throws()
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Subscriptions.ChargeAsync(
            9, new ChargeRequest(UzsAmount.FromTiyin(6624), "cid", "inv"), TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Charge_FailedStatus_IsNotSuccess_NoException()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"subscription_id":9,"payment_id":77,"amount":99000,"status":"failed","error_code":"insufficient_funds","error_message":"Kartada yetarli mablag' yo'q"}""");
        var charge = await TestClients.Create(h).Subscriptions.ChargeAsync(
            9, new ChargeRequest(UzsAmount.FromSom(99_000), "cid-123", "inv-43"), TestContext.Current.CancellationToken);

        Assert.False(charge.Succeeded);
        Assert.True(charge.IsDeclined);
        Assert.Equal(WlcmSubscriptionPaymentStatus.Failed, charge.Status);
        Assert.Equal("insufficient_funds", charge.ErrorCode);
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("processing")]
    public async Task Charge_PendingOrUnknownStatus_NeitherSucceededNorDeclined(string status)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, $$"""{"subscription_id":9,"payment_id":77,"amount":99000,"status":"{{status}}"}""");
        var charge = await TestClients.Create(h).Subscriptions.ChargeAsync(
            9, new ChargeRequest(UzsAmount.FromSom(99_000), "cid-123", "inv-43"), TestContext.Current.CancellationToken);

        Assert.False(charge.Succeeded);
        Assert.False(charge.IsDeclined);
    }

    [Fact]
    public async Task Charge_Success_IsNotDeclined()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"subscription_id":9,"payment_id":77,"amount":99000,"status":"success"}""");
        var charge = await TestClients.Create(h).Subscriptions.ChargeAsync(
            9, new ChargeRequest(UzsAmount.FromSom(99_000), "cid-123", "inv-43"), TestContext.Current.CancellationToken);

        Assert.True(charge.Succeeded);
        Assert.False(charge.IsDeclined);
    }

    [Fact]
    public async Task Refund_UsesQueryParameter()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, SubscriptionJson);
        await TestClients.Create(h).Subscriptions.RefundPaymentAsync(9, 77, TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, h.Requests[0].Method);
        Assert.Equal("/api/v1/subscriptions/9/cancel", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("?subscription_payment_id=77", h.Requests[0].Uri.Query);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Refund_NonPositivePaymentId_Throws_NoRequest(long subscriptionPaymentId)
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.Subscriptions.RefundPaymentAsync(9, subscriptionPaymentId, TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"detail":"Card not found","code":"card_not_found"}""")]
    [InlineData("""{"subscription_id":9,"payment_id":77,"amount":99000}""")]
    public async Task Charge_2xxWithoutStatus_IsInvalidResponse_OutcomeUnknown(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => TestClients.Create(h).Subscriptions.ChargeAsync(
            9, new ChargeRequest(UzsAmount.FromSom(99_000), "cid-123", "inv-43"), TestContext.Current.CancellationToken));

        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.True(ex.OutcomeUnknown);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"id":9,"external_order_id":"sub-1","external_user_id":"cook-7","amount":99000}""")]
    [InlineData("""{"id":9,"external_order_id":null,"external_user_id":"cook-7","amount":99000,"status":"active"}""")]
    public async Task Get_2xxWithoutIdStatusOrOwnIds_IsInvalidResponse(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            TestClients.Create(h).Subscriptions.GetAsync(9, TestContext.Current.CancellationToken));

        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.False(ex.OutcomeUnknown);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"subscription_id":9,"subscription_payment_id":77,"fiscal_number":null,"fiscal_sign":"abc","is_refund":false}""")]
    public async Task GetFiscalReceipt_2xxWithoutNumberOrSign_IsInvalidResponse(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            TestClients.Create(h).Subscriptions.GetFiscalReceiptAsync(9, 77, TestContext.Current.CancellationToken));

        Assert.Equal("invalid_response", ex.ErrorCode);
    }

    [Fact]
    public void ChargeRequest_ToString_HidesCardId()
    {
        var text = new ChargeRequest(UzsAmount.FromSom(99_000), "cid-secret-ish", "inv-43").ToString();
        Assert.DoesNotContain("cid-secret-ish", text, StringComparison.Ordinal);
        Assert.Contains("inv-43", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_ReturnsPending()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.Created, SubscriptionJson);
        var sub = await TestClients.Create(h).Subscriptions.CreateAsync(
            new CreateSubscriptionRequest("sub-1", "cook-7", UzsAmount.FromSom(99_000), new Uri("https://x.uz/r")),
            TestContext.Current.CancellationToken);

        Assert.Equal("""{"external_order_id":"sub-1","external_user_id":"cook-7","amount":99000,"return_url":"https://x.uz/r"}""", Body(h.Requests[0]));
        Assert.Equal(WlcmSubscriptionStatus.Pending, sub.Status);
        Assert.Equal(9, sub.Id);
        Assert.Equal(99_000, sub.Amount.ToWholeSom());
        Assert.NotNull(sub.CreatedAt);
        Assert.True(sub.AdditionalData!.ContainsKey("extra"));
    }

    [Fact]
    public async Task Create_InvalidRequests_NoRequest()
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        var ct = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<ArgumentException>(() => client.Subscriptions.CreateAsync(
            new CreateSubscriptionRequest("a", "u", UzsAmount.FromTiyin(0)), ct));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Subscriptions.CreateAsync(
            new CreateSubscriptionRequest("a", "u", UzsAmount.FromTiyin(150)), ct));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Subscriptions.CreateAsync(
            new CreateSubscriptionRequest("", "u", UzsAmount.FromSom(1)), ct));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Subscriptions.CreateAsync(
            new CreateSubscriptionRequest("a", new string('x', 101), UzsAmount.FromSom(1)), ct));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Subscriptions.ChargeAsync(
            9, new ChargeRequest(UzsAmount.FromSom(1), "cid", ""), ct));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Activate_Get_Cancel_UseExpectedPaths()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, SubscriptionJson);
        h.Enqueue(HttpStatusCode.OK, SubscriptionJson);
        h.Enqueue(HttpStatusCode.OK, SubscriptionJson);
        var s = TestClients.Create(h).Subscriptions;
        var ct = TestContext.Current.CancellationToken;
        await s.ActivateAsync(9, ct);
        await s.GetAsync(9, ct);
        await s.CancelAsync(9, ct);

        Assert.Equal(["/api/v1/subscriptions/9/activate", "/api/v1/subscriptions/9", "/api/v1/subscriptions/9/cancel"],
            h.Requests.Select(r => r.Uri.AbsolutePath));
        Assert.Equal([HttpMethod.Post, HttpMethod.Get, HttpMethod.Post], h.Requests.Select(r => r.Method));
        Assert.Empty(h.Requests[0].Body);
        Assert.Equal(string.Empty, h.Requests[2].Uri.Query);
    }

    [Fact]
    public async Task GetFiscalReceipt_UsesPaymentIdQuery()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"subscription_id":9,"subscription_payment_id":77,"fiscal_number":"123456","fiscal_sign":"abc","qr_code_url":"https://ofd.example/q","is_refund":false,"printed_at":"2026-12-17T10:00:00Z"}""");
        var r = await TestClients.Create(h).Subscriptions.GetFiscalReceiptAsync(9, 77, TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Get, h.Requests[0].Method);
        Assert.Equal("/api/v1/subscriptions/9/fiscal", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("?payment_id=77", h.Requests[0].Uri.Query);
        Assert.Equal("123456", r.FiscalNumber);
        Assert.Equal(new Uri("https://ofd.example/q"), r.QrCodeUrl);
        Assert.False(r.IsRefund);
    }
}
