namespace Wlcm;

/// <summary>
/// The innermost handler of the named <c>"Wlcm"</c> client: refuses to send a write a second time. A payment call that
/// got no clear answer may already have been applied, so a retry handler the application added (for all clients, or
/// without <c>DisableForUnsafeHttpMethods()</c>) must not repeat it. Reads (<c>GET</c>) pass through untouched.
/// </summary>
internal sealed class WlcmSendOnceHandler : DelegatingHandler
{
    internal const string SecondSendMessage =
        "A handler tried to send a WLCM write request again. The package sends a write once: turn retries off for "
        + "unsafe HTTP methods (DisableForUnsafeHttpMethods()), then find out what happened to the first attempt.";

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Method != HttpMethod.Get
            && !(request.Options.TryGetValue(WlcmRequestOptions.WriteGuard, out var guard) && guard.TryEnter()))
        {
            // No guard at all means a copy that lost its options: equally a resend.
            throw new InvalidOperationException(SecondSendMessage);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
