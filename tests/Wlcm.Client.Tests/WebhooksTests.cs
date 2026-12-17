using System.Net;
using System.Text;
using Wlcm.Client.Tests.Support;
using Wlcm.Webhooks;
using Xunit;

namespace Wlcm.Client.Tests;

public class WebhooksTests
{
    private const string WebhookJson = """{"id":7,"url":"https://x.uz/hook","secret_key":"topsecret","events":["payment.success"],"is_active":true,"last_triggered_at":null,"last_status_code":200,"created_at":"2026-12-01T10:00:00Z","extra":1}""";

    private static string Body(RecordedRequest r) => Encoding.UTF8.GetString(r.Body);

    [Fact]
    public async Task Create_SendsUrlAndSecret_ToStringHidesSecret()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.Created, WebhookJson);
        var hook = await TestClients.Create(h).Webhooks.CreateAsync(
            new Uri("https://x.uz/hook"), "topsecret", TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, h.Requests[0].Method);
        Assert.Equal("/api/v1/partners/me/webhooks", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("""{"url":"https://x.uz/hook","secret_key":"topsecret"}""", Body(h.Requests[0]));
        Assert.Equal(7, hook.Id);
        Assert.Equal("topsecret", hook.SecretKey);
        Assert.Equal(["payment.success"], hook.Events);
        Assert.Equal(200, hook.LastStatusCode);
        Assert.DoesNotContain("topsecret", hook.ToString(), StringComparison.Ordinal);
    }

    // The package sends no "events" filter, so nothing depends on the one that comes back: a webhook that WLCM
    // created must not be reported as a failed call over it.
    [Theory]
    [InlineData("""{"id":7,"url":"https://x.uz/hook","events":null,"is_active":true}""")]
    [InlineData("""{"id":7,"url":"https://x.uz/hook","is_active":true}""")]
    public async Task Create_AnswerWithoutEvents_StillReturnsTheWebhook(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.Created, body);
        var hook = await TestClients.Create(h).Webhooks.CreateAsync(
            new Uri("https://x.uz/hook"), "topsecret", TestContext.Current.CancellationToken);

        Assert.Equal(7, hook.Id);
        Assert.Null(hook.Events);
    }

    [Fact]
    public async Task List_ItemWithoutEvents_StillReads()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """[{"id":7,"url":"https://x.uz/hook","events":null,"is_active":true},{"id":8,"url":"https://x.uz/hook2"}]""");
        var hooks = await TestClients.Create(h).Webhooks.ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal([7L, 8L], hooks.Select(x => x.Id));
    }

    [Theory]
    [InlineData("http://x.uz/hook", "Zq9secret")]
    [InlineData("https://x.uz/hook", "  ")]
    [InlineData("https://x.uz/hook", "")]
    public async Task Create_Invalid_NoRequest_NoSecretInMessage(string url, string secret)
    {
        var h = new FakeHttpHandler();
        var client = TestClients.Create(h);
        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Webhooks.CreateAsync(new Uri(url), secret, TestContext.Current.CancellationToken));
        if (secret.Length > 0)
        {
            Assert.DoesNotContain(secret, ex.Message, StringComparison.Ordinal);
        }

        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Create_RelativeUrl_Throws()
    {
        var client = TestClients.Create(new FakeHttpHandler());
        await Assert.ThrowsAsync<ArgumentException>(
            () => client.Webhooks.CreateAsync(new Uri("/hook", UriKind.Relative), "s", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void RequestBody_ToStringHidesSecret()
    {
        var body = new CreateWebhookBody("https://x.uz/hook", "topsecret");
        Assert.DoesNotContain("topsecret", body.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_AcceptsArray()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, "[" + WebhookJson + "]");
        var list = await TestClients.Create(h).Webhooks.ListAsync(TestContext.Current.CancellationToken);
        Assert.Single(list);
        Assert.Equal(HttpMethod.Get, h.Requests[0].Method);
    }

    [Fact]
    public async Task List_AcceptsResultsObject()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"count":1,"results":[""" + WebhookJson + "]}");
        var list = await TestClients.Create(h).Webhooks.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(7, Assert.Single(list).Id);
    }

    [Theory]
    [InlineData("\"nope\"")]
    [InlineData("{\"a\":1}")]
    [InlineData("not json")]
    [InlineData("[{}]")]
    [InlineData("""[{"url":"https://x.uz/hook","events":[],"is_active":true}]""")]
    [InlineData("""[{"id":7,"events":[],"is_active":true}]""")]
    [InlineData("""[{"id":7,"url":null,"events":[],"is_active":true}]""")]
    public async Task List_OtherShape_InvalidResponse(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(
            () => TestClients.Create(h).Webhooks.ListAsync(TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.False(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task Update_OmitsNullFields()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, WebhookJson);
        await TestClients.Create(h).Webhooks.UpdateAsync(
            7, new UpdateWebhookRequest(IsActive: false), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Patch, h.Requests[0].Method);
        Assert.Equal("/api/v1/partners/me/webhooks/7", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("""{"is_active":false}""", Body(h.Requests[0]));
    }

    [Fact]
    public async Task Update_NothingToUpdate_Throws()
    {
        var h = new FakeHttpHandler();
        await Assert.ThrowsAsync<ArgumentException>(
            () => TestClients.Create(h).Webhooks.UpdateAsync(7, new UpdateWebhookRequest(), TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Delete_NoContent()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.NoContent);
        await TestClients.Create(h).Webhooks.DeleteAsync(7, TestContext.Current.CancellationToken);
        Assert.Equal(HttpMethod.Delete, h.Requests[0].Method);
        Assert.Equal("/api/v1/partners/me/webhooks/7", h.Requests[0].Uri.AbsolutePath);
    }

    [Fact]
    public async Task Deliveries_SignsSortedQuery()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"count":1,"next":null,"previous":null,"results":[{"event_type":"payment.success","payload":{"order_id":5},"status":"delivered","attempts":1,"response_code":200,"error_message":null,"next_retry_at":null}]}""");
        var page = await TestClients.Create(h).Webhooks.GetDeliveriesAsync(7, 5, 10, TestContext.Current.CancellationToken);

        Assert.Equal("/api/v1/partners/me/webhooks/7/events", h.Requests[0].Uri.AbsolutePath);
        Assert.Equal("?limit=5&offset=10", h.Requests[0].Uri.Query);
        Assert.True(h.Requests[0].Headers.ContainsKey("X-Signature"));
        Assert.Equal(1, page.Count);
        Assert.Equal("payment.success", page.Results[0].EventType);
        Assert.Equal(5, page.Results[0].Payload.GetProperty("order_id").GetInt32());
    }

    [Fact]
    public async Task Delivery_ToString_OmitsPayload()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"count":1,"next":null,"previous":null,"results":[{"event_type":"payment.success","payload":{"order_id":5,"note":"PAYLOAD-MARKER"},"status":"delivered","attempts":1,"response_code":200,"error_message":null,"next_retry_at":null}]}""");
        var page = await TestClients.Create(h).Webhooks.GetDeliveriesAsync(7, 5, 10, TestContext.Current.CancellationToken);

        var text = page.Results[0].ToString();
        Assert.DoesNotContain("PAYLOAD-MARKER", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Payload", text, StringComparison.Ordinal);
        Assert.Contains("payment.success", text, StringComparison.Ordinal);
        Assert.Contains("delivered", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(101, 0)]
    [InlineData(20, -1)]
    public async Task Deliveries_OutOfRange_Throws(int limit, int offset)
    {
        var h = new FakeHttpHandler();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => TestClients.Create(h).Webhooks.GetDeliveriesAsync(7, limit, offset, TestContext.Current.CancellationToken));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Deliveries_LimitOver100_Throws()
    {
        var client = TestClients.Create(new FakeHttpHandler());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => client.Webhooks.GetDeliveriesAsync(7, 101, 0, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Secret_Is64LowerHex_AndUnique()
    {
        var a = WlcmWebhookSecret.Generate();
        var b = WlcmWebhookSecret.Generate();
        Assert.Matches("^[0-9a-f]{64}$", a);
        Assert.NotEqual(a, b);
    }
}
