namespace Wlcm;

/// <summary>Signs every outgoing request with the credentials carried in its options.</summary>
internal sealed class WlcmSigningHandler(TimeProvider timeProvider) : DelegatingHandler
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.Options.TryGetValue(WlcmRequestOptions.Credentials, out var credentials))
        {
            throw new InvalidOperationException("WLCM credentials are not set");
        }

        // Buffer the content so it can be hashed here and still be sent downstream.
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var timestamp = timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        var signature = WlcmSignature.Compute(
            credentials.ApiSecret, request.Method.Method, WlcmSignature.CanonicalPath(request.RequestUri!), timestamp, body);

        request.Headers.Remove("X-API-Key");
        request.Headers.Remove("X-Timestamp");
        request.Headers.Remove("X-Signature");
        request.Headers.Add("X-API-Key", credentials.ApiKey);
        request.Headers.Add("X-Timestamp", timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.Add("X-Signature", signature);

        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
