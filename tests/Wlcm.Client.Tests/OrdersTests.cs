using System.Net;
using System.Text;
using Wlcm.Client.Tests.Support;
using Wlcm.Orders;
using Xunit;

namespace Wlcm.Client.Tests;

public class OrdersTests
{
    private static string Body(RecordedRequest r) => Encoding.UTF8.GetString(r.Body);

    private static CreateOrderRequest Request(string externalId = "inv-42")
        => new(externalId, UzsAmount.FromSom(500), new Uri("https://x.uz/r"), "Obuna");

    [Fact]
    public async Task Create_SendsTiyin()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":231865,"order_uuid":"3390fbd1-3b99-4fec-9d52-6aa9813aa3f5","external_id":"inv-42","amount":50000,"status":"created"}""");
        await TestClients.Create(h).Orders.CreateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, h.Requests[0].Method);
        Assert.Equal("/api/v1/integrations/orders", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("""{"external_id":"inv-42","amount":50000,"return_url":"https://x.uz/r","description":"Obuna"}""", Body(h.Requests[0]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task Create_InvalidExternalId_NoRequest(int length)
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        var id = new string('a', length);
        await Assert.ThrowsAsync<ArgumentException>(
            () => client.Orders.CreateAsync(Request(id), TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Create_ZeroAmount_NoRequest()
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        var request = new CreateOrderRequest("a", UzsAmount.FromTiyin(0), new Uri("https://x.uz/r"), "d");
        await Assert.ThrowsAsync<ArgumentException>(
            () => client.Orders.CreateAsync(request, TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Create_ParsesCreatedStatus()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":231865,"order_uuid":"3390fbd1-3b99-4fec-9d52-6aa9813aa3f5","external_id":"inv-42","amount":50000,"status":"created"}""");
        var order = await TestClients.Create(h).Orders.CreateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(WlcmOrderStatus.Created, order.Status);
        Assert.Equal(50000, order.Amount.Tiyin);
        Assert.Equal(231865, order.OrderId);
        Assert.Equal(Guid.Parse("3390fbd1-3b99-4fec-9d52-6aa9813aa3f5"), order.OrderUuid);
        Assert.Equal("inv-42", order.ExternalId);
    }

    [Fact]
    public async Task Create_DuplicateExternalId_IsConflict()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.Conflict, """{"detail":"Order already exists with this external_id","code":"conflict"}""");
        var ex = await Assert.ThrowsAsync<WlcmApiException>(
            () => TestClients.Create(h).Orders.CreateAsync(Request(), TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.Conflict, ex.StatusCode);
        Assert.Equal("conflict", ex.ErrorCode);
        Assert.False(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task GetStatus_ParsesStateAndFlags()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":5,"external_order_id":"inv-42","payment_id":9,"amount":500.0,"status":"paid","state":2,"gateway":"click","transaction_id":"t1","is_paid":true,"is_pending":false,"is_cancelled":false,"is_completed":true,"error_code":null,"error_message":null,"created_at":"2026-12-16T11:29:46.184430Z","updated_at":"2026-12-16T11:30:46Z","performed_at":"2026-12-16T11:30:46Z","fiscal_url":null}""");
        var info = await TestClients.Create(h).Orders.GetStatusAsync(5, TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Get, h.Requests[0].Method);
        Assert.Equal("/api/v1/integrations/orders/5/status", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal(WlcmOrderStatus.Paid, info.Status);
        Assert.Equal(WlcmPaymentState.Success, info.State);
        Assert.True(info.IsPaid);
        Assert.True(info.IsCompleted);
        Assert.Equal("inv-42", info.ExternalOrderId);
        Assert.Equal(9, info.PaymentId);
        Assert.Equal("click", info.Gateway);
        Assert.NotNull(info.PerformedAt);
    }

    [Fact]
    public async Task GetStatus_AmountIsSom()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":5,"amount":500.0,"status":"pending","state":1,"created_at":null,"updated_at":null,"performed_at":null,"is_paid":false,"is_pending":true,"is_cancelled":false,"is_completed":false}""");
        var info = await TestClients.Create(h).Orders.GetStatusAsync(5, TestContext.Current.CancellationToken);

        Assert.Equal(50000, info.Amount.Tiyin);
        Assert.Null(info.CreatedAt);
        Assert.Equal(WlcmOrderStatus.Pending, info.Status);
        Assert.Equal(WlcmPaymentState.Pending, info.State);
    }

    [Fact]
    public async Task GenerateLink_SendsProvider()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":5,"external_id":"inv-42","checkout_url":"https://sandbox.wlcm.uz/pay/click/5?return_url=x"}""");
        var link = await TestClients.Create(h).Orders.GenerateLinkAsync(
            5, WlcmProvider.Click, new Uri("https://x.uz/r"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, h.Requests[0].Method);
        Assert.Equal("/api/v1/integrations/generate/link", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("""{"order_id":5,"payment_provider":"click","return_url":"https://x.uz/r"}""", Body(h.Requests[0]));
        Assert.Equal(5, link.OrderId);
        Assert.Equal("https://sandbox.wlcm.uz/pay/click/5?return_url=x", link.CheckoutUrl.OriginalString);
    }

    [Fact]
    public async Task UnknownProvider_Deserializes()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"partner_id":3,"use_percent":true,"providers":[{"name":"newpay","label":"NewPay","icon":null,"hint":null,"percent":1.5,"sort_order":2},{"name":"click","label":"Click","icon":"i","hint":"h","percent":0,"sort_order":1}]}""");
        var result = await TestClients.Create(h).Orders.GetPaymentProvidersAsync(3, TestContext.Current.CancellationToken);

        Assert.Equal("/api/v1/integrations/partners/3/payment-providers", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("newpay", result.Providers[0].Name.Value);
        Assert.Equal(WlcmProvider.Click, result.Providers[1].Name);
        Assert.Equal(1.5m, result.Providers[0].Percent);
        Assert.True(result.UsePercent);
    }

    [Fact]
    public async Task Providers_NullLabel_StillReads()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"partner_id":3,"use_percent":false,"providers":[{"name":"click","label":null,"icon":null,"hint":null,"percent":0,"sort_order":1}]}""");
        var result = await TestClients.Create(h).Orders.GetPaymentProvidersAsync(3, TestContext.Current.CancellationToken);

        Assert.Equal(WlcmProvider.Click, Assert.Single(result.Providers).Name);
        Assert.Null(result.Providers[0].Label);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"partner_id":3,"use_percent":true}""")]
    [InlineData("""{"partner_id":3,"use_percent":true,"providers":null}""")]
    [InlineData("""{"partner_id":3,"use_percent":true,"providers":[{"label":"Click","percent":0,"sort_order":1}]}""")]
    public async Task Providers_2xxWithoutListOrProviderName_IsInvalidResponse(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(
            () => TestClients.Create(h).Orders.GetPaymentProvidersAsync(3, TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"detail":"Order already exists","code":"conflict"}""")]
    [InlineData("""{"order_uuid":"3390fbd1-3b99-4fec-9d52-6aa9813aa3f5","external_id":"inv-42","amount":50000,"status":"created"}""")]
    [InlineData("""{"order_id":231865,"amount":50000,"status":"created"}""")]
    [InlineData("""{"order_id":231865,"external_id":null,"amount":50000,"status":"created"}""")]
    public async Task Create_2xxWithoutOrderIdOrExternalId_IsInvalidResponse_OutcomeUnknown(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(
            () => TestClients.Create(h).Orders.CreateAsync(Request(), TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.True(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task Create_AnswerAsDocumented_WithoutStatus_Reads()
    {
        // WLCM documents the create answer without "status"; the sandbox adds it. Neither may break a create call.
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":123,"order_uuid":"3390fbd1-3b99-4fec-9d52-6aa9813aa3f5","external_id":"order-123","amount":50000}""");
        var order = await TestClients.Create(h).Orders.CreateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(123, order.OrderId);
        Assert.Equal("order-123", order.ExternalId);
        Assert.Null(order.Status);
    }

    [Fact]
    public async Task Create_NullDescription_Throws_NoRequest()
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        var request = new CreateOrderRequest("a", UzsAmount.FromSom(1), new Uri("https://x.uz/r"), null!);
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => client.Orders.CreateAsync(request, TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"order_id":5,"amount":500.0,"status":"pending","state":1}""")]
    [InlineData("""{"order_id":5,"status":"paid","state":2,"is_paid":true}""")]
    [InlineData("""{"order_id":5,"amount":500.0,"state":2,"is_paid":true}""")]
    [InlineData("""{"order_id":5,"amount":500.0,"status":"paid","is_paid":true}""")]
    public async Task GetStatus_2xxWithoutADecisionField_IsInvalidResponse(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(
            () => TestClients.Create(h).Orders.GetStatusAsync(5, TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.False(ex.OutcomeUnknown);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"order_id":5,"external_id":"inv-42"}""")]
    [InlineData("""{"order_id":5,"external_id":"inv-42","checkout_url":null}""")]
    [InlineData("""{"external_id":"inv-42","checkout_url":"https://sandbox.wlcm.uz/pay/click/5"}""")]
    public async Task GenerateLink_2xxWithoutOrderIdOrUrl_IsInvalidResponse(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => TestClients.Create(h).Orders.GenerateLinkAsync(
            5, WlcmProvider.Click, new Uri("https://x.uz/r"), TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"order_id":5}""")]
    public async Task Cancel_2xxWithoutCanceledFlag_IsInvalidResponse_OutcomeUnknown(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(
            () => TestClients.Create(h).Orders.CancelAsync(5, TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.True(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task Cancel_ReturnsCanceled()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"order_id":5,"canceled":true}""");
        Assert.True(await TestClients.Create(h).Orders.CancelAsync(5, TestContext.Current.CancellationToken));
        Assert.Equal(HttpMethod.Post, h.Requests[0].Method);
        Assert.Equal("/api/v1/integrations/orders/5/cancel", h.Requests[0].Uri.AbsolutePath);

        h.Enqueue(HttpStatusCode.BadRequest, """{"detail":"x","code":"bad_request"}""");
        await Assert.ThrowsAsync<WlcmApiException>(
            () => TestClients.Create(h).Orders.CancelAsync(5, TestContext.Current.CancellationToken));
    }
}
