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

    [Theory]
    [InlineData("""{"detail": "invalid_or_expired"}""", "invalid_or_expired")]
    [InlineData("""{"code": "not_found", "detail": "x"}""", "not_found")]
    [InlineData("""{"detail": {"code": "partner_inactive"}}""", "partner_inactive")]
    [InlineData("<html>", null)]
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
}
