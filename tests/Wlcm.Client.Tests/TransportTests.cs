using System.Net;
using Microsoft.Extensions.Logging.Testing;
using Wlcm.Client.Tests.Support;
using Xunit;

namespace Wlcm.Client.Tests;

public class TransportTests
{
    private const string PartnerJson = """{"id":3,"name":"Preppa","company_name":null,"receipt_item_name":null,"email":"x","phone":null,"partner_type":"","status":"1","is_active":true,"created_at":"2026-12-16T11:29:46.184430Z","short_id":"abc","sub_partners":[],"cancel_payment_enabled":false,"show_phone_number":false}""";

    private static WlcmTransport Transport(FakeHttpHandler h, FakeLogger? logger = null)
    {
        var http = new HttpClient(new WlcmSigningHandler(TimeProvider.System) { InnerHandler = h }, disposeHandler: false)
        {
            BaseAddress = new Uri("https://apidev.wlcm.uz/"),
        };
        return new WlcmTransport(http, () => new WlcmCredentials("k1", "s1"), logger ?? new FakeLogger());
    }

    [Fact]
    public async Task GetMe_SignedGet_ParsesPartner()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, PartnerJson);
        var partner = await TestClients.Create(h).Partner.GetMeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Get, h.Requests[0].Method);
        Assert.Equal("/api/v1/partners/me", h.Requests[0].Uri.AbsolutePath);
        Assert.True(h.Requests[0].Headers.ContainsKey("X-Signature"));
        Assert.Equal("k1", h.Requests[0].Headers["X-API-Key"]);
        Assert.Equal("Preppa", partner.Name);
        Assert.Equal("1", partner.Status);
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 11, 29, 46, TimeSpan.Zero).AddTicks(1844300), partner.CreatedAt);
        Assert.NotNull(partner.AdditionalData);
        Assert.Contains("sub_partners", partner.AdditionalData.Keys);
    }

    [Fact]
    public async Task GetMe_TimestampWithoutOffset_IsUtc()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, PartnerJson.Replace("11:29:46.184430Z", "11:29:46"));
        var partner = await TestClients.Create(h).Partner.GetMeAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 11, 29, 46, TimeSpan.Zero), partner.CreatedAt);
    }

    [Fact]
    public void Partner_ToString_HidesContacts()
    {
        var p = new Wlcm.Partner.WlcmPartner(3, "Preppa", null, null, "mail@x.uz", "+998901234567", null, "1", true, null, null, false, false);
        Assert.DoesNotContain("+998901234567", p.ToString());
        Assert.DoesNotContain("mail@x.uz", p.ToString());
    }

    [Fact]
    public async Task ServerError_OnPost_IsOutcomeUnknown()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.BadGateway);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            Transport(h).SendAsync(HttpMethod.Post, "/x", [1], TestContext.Current.CancellationToken));
        Assert.True(ex.OutcomeUnknown);
        Assert.Equal(HttpStatusCode.BadGateway, ex.StatusCode);
    }

    [Fact]
    public async Task ServerError_OnGet_IsNotOutcomeUnknown()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.BadGateway);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => TestClients.Create(h).Partner.GetMeAsync(TestContext.Current.CancellationToken));
        Assert.False(ex.OutcomeUnknown);
        Assert.Equal(HttpStatusCode.BadGateway, ex.StatusCode);
    }

    [Fact]
    public async Task ClientError_OnPost_IsNotOutcomeUnknown_AndCarriesCode()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.Conflict, """{"detail":"Order already exists","code":"conflict"}""");
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            Transport(h).SendAsync(HttpMethod.Post, "/x", [1], TestContext.Current.CancellationToken));
        Assert.False(ex.OutcomeUnknown);
        Assert.Equal("conflict", ex.ErrorCode);
    }

    [Fact]
    public async Task Timeout_OnPost_IsOutcomeUnknown_NotCanceled()
    {
        var h = new FakeHttpHandler();
        h.EnqueueException(new TaskCanceledException());
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            Transport(h).SendAsync(HttpMethod.Post, "/x", [1], TestContext.Current.CancellationToken));
        Assert.True(ex.OutcomeUnknown);
        Assert.Null(ex.StatusCode);
    }

    [Fact]
    public async Task NetworkError_OnGet_IsNotOutcomeUnknown()
    {
        var h = new FakeHttpHandler();
        h.EnqueueException(new HttpRequestException("boom"));
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => TestClients.Create(h).Partner.GetMeAsync(TestContext.Current.CancellationToken));
        Assert.False(ex.OutcomeUnknown);
        Assert.Null(ex.StatusCode);
    }

    /// <summary>What a pipeline handler throws that is neither an HTTP error nor a cancellation (a rejected execution).</summary>
    private sealed class RejectedException() : Exception("rejected-marker");

    [Fact]
    public async Task UnexpectedHandlerException_OnPost_IsWlcmApiException_OutcomeUnknown()
    {
        var h = new FakeHttpHandler();
        var rejected = new RejectedException();
        h.EnqueueException(rejected);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            Transport(h).SendAsync(HttpMethod.Post, "/x", [1], TestContext.Current.CancellationToken));
        Assert.True(ex.OutcomeUnknown);
        Assert.Null(ex.StatusCode);
        Assert.Same(rejected, ex.InnerException);
    }

    [Fact]
    public async Task UnexpectedHandlerException_OnGet_IsWlcmApiException_NotOutcomeUnknown()
    {
        var h = new FakeHttpHandler();
        h.EnqueueException(new RejectedException());
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => TestClients.Create(h).Partner.GetMeAsync(TestContext.Current.CancellationToken));
        Assert.False(ex.OutcomeUnknown);
        Assert.Null(ex.StatusCode);
    }

    [Fact]
    public async Task ErrorBodyWithUnreadableText_OnPost_IsStillWlcmApiException()
    {
        var h = new FakeHttpHandler();
        // A lone surrogate escape: valid JSON syntax whose string cannot be read as text.
        h.Enqueue(HttpStatusCode.BadGateway, """{"detail":"\ud800","code":"\ud800"}""");
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            Transport(h).SendAsync(HttpMethod.Post, "/x", [1], TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.BadGateway, ex.StatusCode);
        Assert.Null(ex.ErrorCode);
        Assert.True(ex.OutcomeUnknown);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"detail":"Not found","code":"not_found"}""")]
    [InlineData("""{"id":3}""")]
    [InlineData("""{"id":3,"name":null}""")]
    public async Task GetMe_2xxWithoutIdOrName_IsInvalidResponse(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => TestClients.Create(h).Partner.GetMeAsync(TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.False(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task CallerCancellation_Propagates()
    {
        var h = new FakeHttpHandler();
        h.EnqueueException(new TaskCanceledException());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Transport(h).SendAsync(HttpMethod.Post, "/x", [1], cts.Token));
    }

    [Fact]
    public async Task TooManyRequests_ExposesRetryAfter()
    {
        var h = new FakeHttpHandler();
        h.Enqueue((HttpStatusCode)429, configure: r => r.Headers.TryAddWithoutValidation("Retry-After", "7"));
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => TestClients.Create(h).Partner.GetMeAsync(TestContext.Current.CancellationToken));
        Assert.Equal(TimeSpan.FromSeconds(7), ex.RetryAfter);
    }

    [Fact]
    public async Task TooManyRequests_ReadsHttpDateRetryAfter()
    {
        var h = new FakeHttpHandler();
        h.Enqueue((HttpStatusCode)429, configure: r => r.Headers.RetryAfter = new(DateTimeOffset.UtcNow.AddMinutes(1)));
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => TestClients.Create(h).Partner.GetMeAsync(TestContext.Current.CancellationToken));
        Assert.InRange(ex.RetryAfter!.Value, TimeSpan.FromSeconds(50), TimeSpan.FromSeconds(61));
    }

    [Fact]
    public async Task InvalidBody_On2xx_IsInvalidResponse_NotOutcomeUnknown()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, "<html>secret-ish</html>");
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => TestClients.Create(h).Partner.GetMeAsync(TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.False(ex.OutcomeUnknown);
        Assert.DoesNotContain("secret-ish", ex.ToString());
    }

    [Fact]
    public async Task InvalidBody_On2xxPost_IsOutcomeUnknown()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, "<html>secret-ish</html>");
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() => TestClients.Create(h).Orders.CancelAsync(1, TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.True(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task Exception_HasNoQueryOrBody()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.BadRequest, """{"detail":"body-secret","code":"bad_request"}""");
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            Transport(h).SendAsync(HttpMethod.Get, "/api/v1/fiscalization?external_id=secret-ish", null, TestContext.Current.CancellationToken));
        Assert.DoesNotContain('?', ex.Path);
        Assert.Equal("/api/v1/fiscalization", ex.Path);
        Assert.DoesNotContain("secret-ish", ex.ToString());
        Assert.DoesNotContain("body-secret", ex.ToString());
    }

    [Fact]
    public async Task Log_HasNoQuery()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK);
        h.Enqueue(HttpStatusCode.BadRequest);
        var logger = new FakeLogger();
        var transport = Transport(h, logger);
        await transport.SendAsync(HttpMethod.Get, "/api/v1/fiscalization?external_id=secret-ish", null, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<WlcmApiException>(() =>
            transport.SendAsync(HttpMethod.Get, "/api/v1/fiscalization?external_id=secret-ish", null, TestContext.Current.CancellationToken));

        Assert.Equal(2, logger.Collector.Count);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Debug, logger.Collector.GetSnapshot()[0].Level);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, logger.Collector.GetSnapshot()[1].Level);
        foreach (var record in logger.Collector.GetSnapshot())
        {
            Assert.DoesNotContain("?", record.Message);
            Assert.DoesNotContain("secret-ish", record.Message);
            Assert.Contains("/api/v1/fiscalization", record.Message);
        }
    }

    [Fact]
    public async Task PostBody_IsSentAsJson_AndSigned()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK);
        await Transport(h).SendAsync(HttpMethod.Post, "/x", """{"a":1}"""u8.ToArray(), TestContext.Current.CancellationToken);
        Assert.Equal("""{"a":1}""", System.Text.Encoding.UTF8.GetString(h.Requests[0].Body));
        Assert.Equal("application/json", h.Requests[0].Headers["Content-Type"]);
        Assert.True(h.Requests[0].Headers.ContainsKey("X-Signature"));
    }
}
