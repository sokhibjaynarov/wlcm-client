using System.Net;
using System.Text;
using Wlcm.Checkout;
using Wlcm.Client.Tests.Support;
using Xunit;

namespace Wlcm.Client.Tests;

public class CheckoutTests
{
    private static string Body(RecordedRequest r) => Encoding.UTF8.GetString(r.Body);

    private static CreateCheckoutRequest Request(WlcmProvider provider, string? externalId = "probe-c-1", long som = 500)
        => new(UzsAmount.FromSom(som), new Uri("https://x.uz/r"), provider, externalId);

    [Fact]
    public async Task Create_Click_SendsTiyin()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":231866,"external_id":"probe-c-1","state":1,"payment_session":null,"checkout_url":"https://sandbox.wlcm.uz/pay/click/231866?return_url=https%3A%2F%2Fx.uz%2Fr","message":null,"transaction_id":null,"otp_sent_phone":null,"cid":null}""");
        var result = await TestClients.Create(h).Checkout.CreateAsync(Request(WlcmProvider.Click), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, h.Requests[0].Method);
        Assert.Equal("/api/v1/integrations/checkout", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("""{"external_id":"probe-c-1","amount":50000,"payment_provider":"click","return_url":"https://x.uz/r"}""", Body(h.Requests[0]));
        Assert.Equal(231866, result.OrderId);
        Assert.Equal("probe-c-1", result.ExternalId);
        Assert.Equal(WlcmPaymentState.Pending, result.State);
        Assert.NotNull(result.CheckoutUrl);
        Assert.Null(result.QrContent);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"detail":"Provider is not available","code":"bad_request"}""")]
    [InlineData("""{"state":1,"checkout_url":"https://sandbox.wlcm.uz/pay/click/1"}""")]
    public async Task Create_2xxWithoutOrderId_IsInvalidResponse_OutcomeUnknown(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            TestClients.Create(h).Checkout.CreateAsync(Request(WlcmProvider.Click), TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.True(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task Create_SendsTrimmedLowerCaseProvider()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":1,"state":1}""");
        await TestClients.Create(h).Checkout.CreateAsync(Request(new WlcmProvider("  Click ")), TestContext.Current.CancellationToken);
        Assert.Equal("""{"external_id":"probe-c-1","amount":50000,"payment_provider":"click","return_url":"https://x.uz/r"}""", Body(h.Requests[0]));
    }

    [Fact]
    public async Task Create_WithoutExternalId_OmitsIt()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":1,"state":1}""");
        await TestClients.Create(h).Checkout.CreateAsync(Request(WlcmProvider.Click, null), TestContext.Current.CancellationToken);
        Assert.Equal("""{"amount":50000,"payment_provider":"click","return_url":"https://x.uz/r"}""", Body(h.Requests[0]));
    }

    [Theory]
    [InlineData("card")]
    [InlineData("Card")]
    [InlineData("  CARD ")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_CardOrEmptyProvider_Throws_NoRequest(string provider)
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Checkout.CreateAsync(Request(new WlcmProvider(provider)), TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
        Assert.DoesNotContain("probe-c-1", ex.Message);
        Assert.DoesNotContain("x.uz", ex.Message);
    }

    [Fact]
    public async Task Create_CardProvider_MessageExplainsWebView()
    {
        var client = TestClients.Create(new FakeHttpHandler());
        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Checkout.CreateAsync(Request(new WlcmProvider("card")), TestContext.Current.CancellationToken));
        Assert.Contains("card entry happens in the WLCM web view", ex.Message);
    }

    [Fact]
    public async Task Create_UzQr_ReturnsQrContent()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":7,"external_id":"q","state":1,"payment_session":"s1","checkout_url":null,"message":"uzqr://pay/7","qr_content":"uzqr://pay/7","transaction_id":null,"otp_sent_phone":null,"cid":null}""");
        var result = await TestClients.Create(h).Checkout.CreateAsync(Request(WlcmProvider.UzQr, "q"), TestContext.Current.CancellationToken);
        Assert.Equal("uzqr://pay/7", result.QrContent);
        Assert.Null(result.CheckoutUrl);
        Assert.Equal("""{"external_id":"q","amount":50000,"payment_provider":"uzqr","return_url":"https://x.uz/r"}""", Body(h.Requests[0]));
    }

    [Fact]
    public async Task Create_KeepsUnknownFields()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":7,"state":1,"payment_session":"ps","extra":5}""");
        var result = await TestClients.Create(h).Checkout.CreateAsync(Request(WlcmProvider.Click), TestContext.Current.CancellationToken);
        Assert.NotNull(result.AdditionalData);
        Assert.True(result.AdditionalData!.ContainsKey("payment_session"));
        Assert.True(result.AdditionalData.ContainsKey("extra"));
    }

    [Fact]
    public async Task Create_ZeroAmount_Throws()
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        var request = new CreateCheckoutRequest(UzsAmount.FromTiyin(0), new Uri("https://x.uz/r"), WlcmProvider.Click);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Checkout.CreateAsync(request, TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Create_LongExternalId_Throws()
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        await Assert.ThrowsAsync<ArgumentException>(
            () => client.Checkout.CreateAsync(Request(WlcmProvider.Click, new string('a', 101)), TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }
}
