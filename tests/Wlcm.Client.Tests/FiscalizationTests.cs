using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using Wlcm.Client.Tests.Support;
using Wlcm.Fiscalization;
using Xunit;

namespace Wlcm.Client.Tests;

public class FiscalizationTests
{
    private const string ReceiptJson =
        """{"id":5,"payment_id":77,"order_id":15,"fiscal_sign":"SIGN","fiscal_number":"123","qr_code_url":"https://ofd.example/q/1","receipt_type":"sale","is_refund":false,"printed_at":"2026-12-17T10:00:00Z","extra":1}""";

    [Fact]
    public void Query_Empty_Throws()
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        Assert.Throws<ArgumentException>(() => { _ = client.Fiscalization.GetAsync(new FiscalReceiptQuery(), TestContext.Current.CancellationToken); });
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Get_ByExternalId_SignsQuery()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, ReceiptJson);
        var receipt = await TestClients.Create(h).Fiscalization.GetAsync(
            new FiscalReceiptQuery(ExternalId: "inv-42"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Get, h.Requests[0].Method);
        Assert.Equal("/api/v1/fiscalization", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("?external_id=inv-42", h.Requests[0].Uri.Query);
        Assert.True(h.Requests[0].Headers.ContainsKey("X-Signature"));
        Assert.Equal("SIGN", receipt.FiscalSign);
        Assert.Equal(77, receipt.PaymentId);
        Assert.NotNull(receipt.QrCodeUrl);
    }

    [Fact]
    public async Task Get_ByIds_FormatsInvariantly()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, ReceiptJson);
        await TestClients.Create(h).Fiscalization.GetAsync(
            new FiscalReceiptQuery(FiscalId: 5, PaymentId: 77), TestContext.Current.CancellationToken);
        Assert.Equal("?fiscal_id=5&payment_id=77", h.Requests[0].Uri.Query);
    }

    [Fact]
    public async Task Register_ItemPriceInTiyin()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"message":"ok","fiscal_id":5,"fiscal_number":"123","fiscal_sign":"SIGN","is_refund":false}""");
        var reg = await TestClients.Create(h).Fiscalization.RegisterAsync(
            new RegisterFiscalReceiptRequest(
                [new WlcmFiscalItem("Lunch", UzsAmount.FromSom(1200), 2, Discount: UzsAmount.FromSom(100), Code: "10202001001000000")],
                PaymentId: 77),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, h.Requests[0].Method);
        Assert.Equal("/api/v1/fiscalization/register", h.Requests[0].Uri.AbsolutePath);
        var body = Encoding.UTF8.GetString(h.Requests[0].Body);
        Assert.Equal(
            """{"items":[{"title":"Lunch","price":120000,"count":2,"discount":10000,"code":"10202001001000000"}],"payment_id":77}""",
            body);
        Assert.Equal(5, reg.FiscalId);
    }

    [Fact]
    public async Task Register_Invalid_Throws()
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        var item = new WlcmFiscalItem("x", UzsAmount.FromSom(1), 1);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Fiscalization.RegisterAsync(
            new RegisterFiscalReceiptRequest([], PaymentId: 1), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Fiscalization.RegisterAsync(
            new RegisterFiscalReceiptRequest([item]), TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Register_ItemWithoutTitle_Throws_NoRequest(string? title)
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Fiscalization.RegisterAsync(
            new RegisterFiscalReceiptRequest([new WlcmFiscalItem(title!, UzsAmount.FromSom(1), 1)], PaymentId: 1),
            TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public void FiscalItem_ToString_HidesPinfl()
    {
        var item = new WlcmFiscalItem("x", UzsAmount.FromSom(1), 1, Pinfl: "12345678901234");
        Assert.DoesNotContain("12345678901234", item.ToString());
    }

    [Fact]
    public void ExperimentalAttribute_OnFiscalizationSurface()
    {
        foreach (var type in new[] { typeof(IWlcmFiscalization), typeof(WlcmFiscalItem), typeof(RegisterFiscalReceiptRequest) })
        {
            var attr = (ExperimentalAttribute?)Attribute.GetCustomAttribute(type, typeof(ExperimentalAttribute));
            Assert.Equal("WLCM0001", attr?.DiagnosticId);
        }

        var property = typeof(IWlcmClient).GetProperty(nameof(IWlcmClient.Fiscalization))!;
        Assert.NotNull(Attribute.GetCustomAttribute(property, typeof(ExperimentalAttribute)));
    }
}
