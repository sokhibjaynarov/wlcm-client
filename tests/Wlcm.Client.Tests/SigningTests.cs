using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Wlcm.Client.Tests.Support;
using Xunit;

namespace Wlcm.Client.Tests;

public class SigningTests
{
    private sealed record Vector(
        string Name, string Secret, string Method, string Path, (string Key, string Value)[] Query,
        long TimestampMs, string Body, string CanonicalPath, string Signature)
    {
        public byte[] BodyBytes => Encoding.UTF8.GetBytes(Body);

        // Encode the decoded pairs the way a caller would, so CanonicalPath must decode and re-encode.
        public Uri Uri => new("https://apidev.wlcm.uz" + Path + (Query.Length == 0
            ? string.Empty
            : "?" + string.Join('&', Query.Select(q => $"{Uri_Escape(q.Key)}={Uri_Escape(q.Value)}"))));

        private static string Uri_Escape(string s) => Uri.EscapeDataString(s);
    }

    private static readonly Dictionary<string, Vector> Fixture = LoadFixture();

    public static TheoryData<string> Vectors => [.. Fixture.Keys];

    private static Dictionary<string, Vector> LoadFixture()
    {
        var file = System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", "signing-vectors.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        return doc.RootElement.EnumerateArray().Select(e => new Vector(
            e.GetProperty("name").GetString()!,
            e.GetProperty("secret").GetString()!,
            e.GetProperty("method").GetString()!,
            e.GetProperty("path").GetString()!,
            [.. e.GetProperty("query").EnumerateArray().Select(p => (p[0].GetString()!, p[1].GetString()!))],
            e.GetProperty("timestamp_ms").GetInt64(),
            e.GetProperty("body").GetString()!,
            e.GetProperty("canonical_path").GetString()!,
            e.GetProperty("signature").GetString()!)).ToDictionary(v => v.Name);
    }

    [Fact]
    public void Fixture_HasEightVectors() => Assert.Equal(8, Fixture.Count);

    [Theory, MemberData(nameof(Vectors))]
    public void Compute_MatchesPythonVector(string name)
    {
        var v = Fixture[name];
        Assert.Equal(v.CanonicalPath, WlcmSignature.CanonicalPath(v.Uri));
        Assert.Equal(v.Signature, WlcmSignature.Compute(v.Secret, v.Method, v.CanonicalPath, v.TimestampMs, v.BodyBytes));
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, byte[]? body, WlcmCredentials? credentials)
    {
        var request = new HttpRequestMessage(method, new Uri("https://apidev.wlcm.uz" + path));
        if (body is not null)
        {
            request.Content = new ByteArrayContent(body);
        }

        if (credentials is not null)
        {
            request.Options.Set(WlcmRequestOptions.Credentials, credentials);
        }

        return request;
    }

    private static (HttpClient Client, FakeHttpHandler Inner) Pipeline(FakeTimeProvider clock)
    {
        var inner = new FakeHttpHandler();
        var client = new HttpClient(new WlcmSigningHandler(clock) { InnerHandler = inner }, disposeHandler: false);
        return (client, inner);
    }

    [Fact]
    public async Task Handler_SetsHeaders_FromFakeClock()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(1_766_000_000_000));
        var (client, inner) = Pipeline(clock);
        inner.Enqueue(HttpStatusCode.OK);
        var body = Encoding.UTF8.GetBytes("""{"a":1}""");

        using var response = await client.SendAsync(
            Request(HttpMethod.Post, "/api/v1/integrations/orders", body, new WlcmCredentials("k1", "s1")),
            TestContext.Current.CancellationToken);

        var sent = Assert.Single(inner.Requests);
        Assert.Equal("k1", sent.Headers["X-API-Key"]);
        Assert.Equal("1766000000000", sent.Headers["X-Timestamp"]);
        Assert.Equal(
            WlcmSignature.Compute("s1", "POST", "/api/v1/integrations/orders", 1_766_000_000_000, body),
            sent.Headers["X-Signature"]);
    }

    [Fact]
    public async Task Handler_SignsBodylessRequest_WithEmptyBodyHash()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(1_766_000_000_000));
        var (client, inner) = Pipeline(clock);
        inner.Enqueue(HttpStatusCode.OK);

        using var response = await client.SendAsync(
            Request(HttpMethod.Get, "/api/v1/partners/me", null, new WlcmCredentials("k1", "s1")),
            TestContext.Current.CancellationToken);

        Assert.Equal(
            WlcmSignature.Compute("s1", "GET", "/api/v1/partners/me", 1_766_000_000_000, []),
            inner.Requests[0].Headers["X-Signature"]);
    }

    [Fact]
    public async Task Handler_WithoutCredentials_Throws()
    {
        var (client, inner) = Pipeline(new FakeTimeProvider());
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.SendAsync(Request(HttpMethod.Get, "/api/v1/partners/me", null, null), TestContext.Current.CancellationToken));
        Assert.Equal("WLCM credentials are not set", ex.Message);
        Assert.Empty(inner.Requests);
    }

    [Fact]
    public async Task Handler_BodyStillReadableDownstream()
    {
        var (client, inner) = Pipeline(new FakeTimeProvider());
        inner.Enqueue(HttpStatusCode.OK);
        var body = Encoding.UTF8.GetBytes("""{"description":"Obuna — dekabr"}""");

        using var response = await client.SendAsync(
            Request(HttpMethod.Post, "/api/v1/integrations/checkout", body, new WlcmCredentials("k1", "s1")),
            TestContext.Current.CancellationToken);

        Assert.Equal(body, inner.Requests[0].Body);
    }
}
