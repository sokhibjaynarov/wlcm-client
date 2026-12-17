using System.Net;
using System.Text;
using Wlcm.Client.Tests.Support;
using Wlcm.Onboarding;
using Xunit;

namespace Wlcm.Client.Tests;

public class OnboardingTests
{
    [Fact]
    public async Task ResolvePath_SkipsNotFound_ReturnsFirstValidPath()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.NotFound);
        h.Enqueue(HttpStatusCode.OK, """{"valid": true}""");
        var path = await new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
            .ResolvePathAsync("tok-123", TestContext.Current.CancellationToken);
        Assert.Equal("/partners/onboarding/", path);
        Assert.Equal("https://apidev.wlcm.uz/partners/onboarding/?token=tok-123", h.Requests[1].Uri.ToString());
    }

    [Fact]
    public async Task ResolvePath_ForbiddenIp_ThrowsWithCode_WithoutToken()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.Forbidden, """{"detail": "ip_not_allowed"}""");
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/"))).ResolvePathAsync("tok-SECRET", TestContext.Current.CancellationToken));
        Assert.Equal("ip_not_allowed", ex.ErrorCode);
        Assert.Equal("/api/v1/partners/onboarding/", ex.Path);
        Assert.DoesNotContain("tok-SECRET", ex.ToString());
    }

    [Fact]
    public async Task Register_PostsName_ReturnsCredentials()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, """{"id": 7, "name": "Preppa", "api_key": "k1", "api_secret": "s1"}""");
        var r = await new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
            .RegisterAsync("tok", "Preppa", "/api/v1/partners/onboarding/", TestContext.Current.CancellationToken);
        Assert.Equal(new WlcmOnboardingResult(7, "Preppa", new WlcmCredentials("k1", "s1")), r);
        Assert.Equal("""{"name":"Preppa"}""", Encoding.UTF8.GetString(h.Requests[0].Body));
        Assert.Equal(HttpMethod.Post, h.Requests[0].Method);
    }

    [Fact]
    public void Credentials_ToString_HidesSecret()
        => Assert.DoesNotContain("s1", new WlcmCredentials("k1", "s1").ToString());

    [Fact]
    public void Credentials_ToString_HidesKey()
        => Assert.DoesNotContain("KEY-k1", new WlcmCredentials("KEY-k1", "s1").ToString(), StringComparison.Ordinal);

    [Fact]
    public void OnboardingResult_ToString_HidesKeyAndSecret()
    {
        var text = new WlcmOnboardingResult(7, "Preppa", new WlcmCredentials("KEY-k1", "SECRET-s1")).ToString();
        Assert.DoesNotContain("KEY-k1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET-s1", text, StringComparison.Ordinal);
        Assert.Contains("Preppa", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"id": 7, "name": null, "api_key": "k1", "api_secret": "s1"}""")]
    [InlineData("""{"id": 7, "api_key": "k1", "api_secret": "s1"}""")]
    public async Task Register_AnswerWithoutName_StillReturnsTheCredentials(string body)
    {
        // WLCM shows the secret once: an answer that carries it is never thrown away over the name.
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var r = await new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
            .RegisterAsync("tok", "Preppa", "/api/v1/partners/onboarding/", TestContext.Current.CancellationToken);
        Assert.Equal(new WlcmOnboardingResult(7, "Preppa", new WlcmCredentials("k1", "s1")), r);
    }

    [Theory]
    [InlineData("""{"id": null, "name": "Preppa", "api_key": "k1", "api_secret": "s1"}""", null)]
    [InlineData("""{"name": "Preppa", "api_key": "k1", "api_secret": "s1"}""", null)]
    [InlineData("""{"id": {"value": 7}, "name": "Preppa", "api_key": "k1", "api_secret": "s1"}""", null)]
    [InlineData("""{"id": "7", "name": ["Preppa"], "api_key": "k1", "api_secret": "s1"}""", 7L)]
    public async Task Register_AnswerWithUnreadableIdOrName_StillReturnsTheCredentials(string body, long? id)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var r = await new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
            .RegisterAsync("tok", "Preppa", "/api/v1/partners/onboarding/", TestContext.Current.CancellationToken);
        Assert.Equal(id, r.Id);
        Assert.Equal("Preppa", r.Name);
        Assert.Equal(new WlcmCredentials("k1", "s1"), r.Credentials);
    }

    private sealed class RejectedException() : Exception("rejected-marker");

    [Fact]
    public async Task Register_UnexpectedHandlerException_IsWlcmApiException_OutcomeUnknown()
    {
        var h = new FakeHttpHandler();
        h.EnqueueException(new RejectedException());
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
                .RegisterAsync("tok-SECRET", "Preppa", "/api/v1/partners/onboarding/", TestContext.Current.CancellationToken));
        Assert.True(ex.OutcomeUnknown);
        Assert.DoesNotContain("tok-SECRET", ex.ToString());
    }

    [Fact]
    public void ErrorParser_CodeThatIsNotReadableText_IsNoCode()
        => Assert.Null(WlcmErrorParser.Parse("""{"code":"\ud800","detail":"x"}"""u8));

    [Theory]
    [InlineData("""{"detail": "invalid_or_expired"}""", "invalid_or_expired")]
    [InlineData("""{"code": "not_found", "detail": "x"}""", "not_found")]
    [InlineData("""{"detail": {"code": "partner_inactive"}}""", "partner_inactive")]
    [InlineData("<html>", null)]
    [InlineData("""{"detail": "Not Found"}""", null)]
    [InlineData("""{"detail": "Order already exists with this external_id", "code": "conflict"}""", "conflict")]
    [InlineData("""{"code": "Order already exists", "detail": "conflict"}""", "conflict")]
    [InlineData("""{"error": "Invalid signature"}""", null)]
    [InlineData("""{"detail": {"code": "Partner Inactive"}}""", null)]
    [InlineData("""{"code": "a-b.c_9"}""", "a-b.c_9")]
    [InlineData("""{"code": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("""{"code": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""", null)]
    [InlineData("""{"code": "Conflict"}""", null)]
    public void ErrorParser_PicksCode(string body, string? expected)
        => Assert.Equal(expected, WlcmErrorParser.Parse(Encoding.UTF8.GetBytes(body)));

    private sealed class ThrowingContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => throw new IOException("connection reset");

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }

    [Fact]
    public async Task Register_BodyReadFails_OutcomeUnknown_WithoutToken()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, configure: r => r.Content = new ThrowingContent());
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
                .RegisterAsync("tok-SECRET", "Preppa", "/api/v1/partners/onboarding/", TestContext.Current.CancellationToken));
        Assert.True(ex.OutcomeUnknown);
        Assert.DoesNotContain("tok-SECRET", ex.ToString());
    }

    [Fact]
    public async Task ResolvePath_BodyReadFails_OutcomeKnown_WithoutToken()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, configure: r => r.Content = new ThrowingContent());
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
                .ResolvePathAsync("tok-SECRET", TestContext.Current.CancellationToken));
        Assert.False(ex.OutcomeUnknown);
        Assert.DoesNotContain("tok-SECRET", ex.ToString());
    }

    [Fact]
    public async Task Register_ServerError_OutcomeUnknown()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.InternalServerError, """{"detail": "boom", "code": "internal_error"}""");
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
                .RegisterAsync("tok-SECRET", "Preppa", "/api/v1/partners/onboarding/", TestContext.Current.CancellationToken));
        Assert.True(ex.OutcomeUnknown);
        Assert.Equal("internal_error", ex.ErrorCode);
        Assert.DoesNotContain("tok-SECRET", ex.ToString());
    }

    [Fact]
    public async Task Register_ClientError_OutcomeKnown()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.Forbidden, """{"detail": "partner_inactive"}""");
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
                .RegisterAsync("tok", "Preppa", "/api/v1/partners/onboarding/", TestContext.Current.CancellationToken));
        Assert.False(ex.OutcomeUnknown);
        Assert.Equal("partner_inactive", ex.ErrorCode);
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("""{"id": 7, "name": "Preppa"}""")]
    public async Task Register_UnreadableSuccess_InvalidResponse_OutcomeUnknown(string body)
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
                .RegisterAsync("tok", "Preppa", "/api/v1/partners/onboarding/", TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.True(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task ResolvePath_UnreadableSuccess_InvalidResponse_OutcomeKnown()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.OK, "<html>");
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
                .ResolvePathAsync("tok", TestContext.Current.CancellationToken));
        Assert.Equal("invalid_response", ex.ErrorCode);
        Assert.False(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task ResolvePath_ServerError_OutcomeKnown()
    {
        var h = new FakeHttpHandler();
        h.Enqueue(HttpStatusCode.ServiceUnavailable);
        var ex = await Assert.ThrowsAsync<WlcmApiException>(() =>
            new WlcmOnboardingClient(h.CreateClient(new("https://apidev.wlcm.uz/")))
                .ResolvePathAsync("tok", TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
        Assert.False(ex.OutcomeUnknown);
    }
}
