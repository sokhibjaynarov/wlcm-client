using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using Wlcm.Client.Tests.Support;
using Wlcm.Fiscalization;
using Wlcm.Split;
using Xunit;

namespace Wlcm.Client.Tests;

public class SplitTests
{
    private const string ResultJson =
        """{"payment_id":77,"split_type":"fixed","total_recipients":1,"total_split_amount":"1500.00","splits":[{"id":1,"recipient_type":"partner","recipient_id":11,"split_type":"fixed","amount":"1500.00","percent_value":null,"state":1,"state_text":"pending"}]}""";

    private static Task<WlcmSplitResult> Create(IWlcmClient client, params WlcmSplitRecipient[] recipients)
        => client.Split.CreateAsync(77, recipients, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Split_PercentSumNot100_Throws()
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        await Assert.ThrowsAsync<ArgumentException>(() => Create(client,
            WlcmSplitRecipient.Percent(1, WlcmSplitRecipientType.Partner, 60),
            WlcmSplitRecipient.Percent(2, WlcmSplitRecipientType.Partner, 30)));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Split_PercentOutOfRange_Throws()
    {
        var client = TestClients.Create(new FakeHttpHandler());
        await Assert.ThrowsAsync<ArgumentException>(() => Create(client,
            WlcmSplitRecipient.Percent(1, WlcmSplitRecipientType.Partner, 0),
            WlcmSplitRecipient.Percent(2, WlcmSplitRecipientType.Partner, 100)));
        await Assert.ThrowsAsync<ArgumentException>(() => Create(client,
            WlcmSplitRecipient.Percent(1, WlcmSplitRecipientType.Partner, 101)));
    }

    [Fact]
    public async Task Split_Empty_Throws()
        => await Assert.ThrowsAsync<ArgumentException>(() => Create(TestClients.Create(new FakeHttpHandler())));

    [Fact]
    public async Task Split_MixedTypes_Throws()
    {
        var h = new FakeHttpHandler();
        await Assert.ThrowsAsync<ArgumentException>(() => Create(TestClients.Create(h),
            WlcmSplitRecipient.Percent(1, WlcmSplitRecipientType.Partner, 100),
            WlcmSplitRecipient.Fixed(2, WlcmSplitRecipientType.Partner, UzsAmount.FromSom(10))));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Split_DuplicateRecipient_Throws()
    {
        var h = new FakeHttpHandler();
        await Assert.ThrowsAsync<ArgumentException>(() => Create(TestClients.Create(h),
            WlcmSplitRecipient.Fixed(1, WlcmSplitRecipientType.Brand, UzsAmount.FromSom(10)),
            WlcmSplitRecipient.Fixed(1, WlcmSplitRecipientType.Brand, UzsAmount.FromSom(20))));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Split_Fixed_SendsSom()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, ResultJson);
        var result = await Create(TestClients.Create(h),
            WlcmSplitRecipient.Fixed(11, WlcmSplitRecipientType.Partner, UzsAmount.FromSom(1500)));

        Assert.Equal(HttpMethod.Post, h.Requests[0].Method);
        Assert.Equal("/api/v1/payments/77/split", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal(
            """{"recipients":[{"recipient_id":11,"recipient_type":"partner","split_type":"fixed","amount":1500,"send_ofd":false}]}""",
            Encoding.UTF8.GetString(h.Requests[0].Body));
        Assert.Equal(1500, result.TotalSplitAmount.ToWholeSom());
        Assert.Equal(1500m, result.Splits[0].Amount);
        Assert.Null(result.Splits[0].PercentValue);
    }

    [Fact]
    public async Task Split_ItemWithoutTitle_Throws_NoRequest()
    {
        var h = new FakeHttpHandler();
        await Assert.ThrowsAsync<ArgumentException>(() => Create(TestClients.Create(h),
            WlcmSplitRecipient.Fixed(1, WlcmSplitRecipientType.Brand, UzsAmount.FromSom(10), items: [new WlcmFiscalItem(null!, UzsAmount.FromSom(1), 1)])));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Split_NullItem_Throws_NoRequest()
    {
        var h = new FakeHttpHandler();
        await Assert.ThrowsAsync<ArgumentException>(() => Create(TestClients.Create(h),
            WlcmSplitRecipient.Fixed(1, WlcmSplitRecipientType.Brand, UzsAmount.FromSom(10), items: [null!])));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Split_Percent_SendsPercentAndItems()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"payment_id":77,"split_type":"percent","total_recipients":2,"total_split_amount":3000,"splits":[{"id":1,"recipient_type":"brand","recipient_id":1,"split_type":"percent","amount":"60","percent_value":"60","state":1}]}""");
        var result = await Create(TestClients.Create(h),
            WlcmSplitRecipient.Percent(1, WlcmSplitRecipientType.Brand, 60.5m, "main", [new WlcmFiscalItem("x", UzsAmount.FromSom(1), 1)], sendOfd: true),
            WlcmSplitRecipient.Percent(2, WlcmSplitRecipientType.Brand, 39.5m));

        Assert.Equal(
            """{"recipients":[{"recipient_id":1,"recipient_type":"brand","split_type":"percent","amount":60.5,"description":"main","items":[{"title":"x","price":100,"count":1}],"send_ofd":true},{"recipient_id":2,"recipient_type":"brand","split_type":"percent","amount":39.5,"send_ofd":false}]}""",
            Encoding.UTF8.GetString(h.Requests[0].Body));
        Assert.Equal(60m, result.Splits[0].PercentValue);
    }

    [Fact]
    public async Task Split_Percent_SendsPercentageInAmount()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, ResultJson);
        await Create(TestClients.Create(h),
            WlcmSplitRecipient.Percent(11, WlcmSplitRecipientType.Partner, 60),
            WlcmSplitRecipient.Percent(12, WlcmSplitRecipientType.Brand, 40));

        var body = Encoding.UTF8.GetString(h.Requests[0].Body);
        Assert.Equal(
            """{"recipients":[{"recipient_id":11,"recipient_type":"partner","split_type":"percent","amount":60,"send_ofd":false},{"recipient_id":12,"recipient_type":"brand","split_type":"percent","amount":40,"send_ofd":false}]}""",
            body);
        Assert.DoesNotContain("\"percent\":", body);
    }

    [Fact]
    public async Task Get_ReturnsSplit()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, ResultJson);
        var result = await TestClients.Create(h).Split.GetAsync(77, TestContext.Current.CancellationToken);
        Assert.Equal(HttpMethod.Get, h.Requests[0].Method);
        Assert.Equal("/api/v1/payments/77/split", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal(WlcmSplitRecipientType.Partner.Value, result.Splits[0].RecipientType);
    }

    [Fact]
    public void ExperimentalAttribute_OnSplitAndFiscalization()
    {
        foreach (var type in new[] { typeof(IWlcmSplit), typeof(Wlcm.Fiscalization.IWlcmFiscalization), typeof(WlcmSplitRecipient), typeof(WlcmSplitResult) })
        {
            var attr = (ExperimentalAttribute?)Attribute.GetCustomAttribute(type, typeof(ExperimentalAttribute));
            Assert.Equal("WLCM0001", attr?.DiagnosticId);
        }

        Assert.NotNull(Attribute.GetCustomAttribute(typeof(IWlcmClient).GetProperty(nameof(IWlcmClient.Split))!, typeof(ExperimentalAttribute)));
    }
}
