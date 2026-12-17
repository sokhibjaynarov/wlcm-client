using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.Logging;

namespace Wlcm;

/// <summary>
/// Sends one request and maps every failure to <see cref="WlcmApiException"/>. Never retries.
/// Exceptions and logs carry the method, the path without its query and the status, nothing else.
/// </summary>
/// <remarks>
/// Whatever the handler pipeline throws (a resilience timeout, a broken circuit, a handler's own exception) becomes a
/// <see cref="WlcmApiException"/> with the original as its inner exception, so a write that may have reached WLCM
/// always says <c>OutcomeUnknown</c>. Only the caller's own cancellation passes through unchanged.
/// </remarks>
internal sealed class WlcmTransport(HttpClient http, Func<WlcmCredentials> credentials, ILogger logger)
{
    public async Task<T> SendAsync<T>(
        HttpMethod method, string pathAndQuery, byte[]? jsonBody, JsonTypeInfo<T> responseType, CancellationToken ct)
        where T : class
    {
        var (status, body, path) = await SendCoreAsync(method, pathAndQuery, jsonBody, ct).ConfigureAwait(false);
        try
        {
            var parsed = JsonSerializer.Deserialize(body, responseType);
            if (parsed is not null)
            {
                return parsed;
            }
        }
        catch (JsonException)
        {
            // Falls through to invalid_response; the body is never put into the exception.
        }

        throw new WlcmApiException(method.Method, path, status, "invalid_response", null, outcomeUnknown: method != HttpMethod.Get);
    }

    /// <summary>Sends a request and returns the parsed JSON root, for responses whose shape varies.</summary>
    public async Task<(HttpStatusCode Status, JsonElement Root)> SendForJsonAsync(
        HttpMethod method, string pathAndQuery, byte[]? jsonBody, CancellationToken ct)
    {
        var (status, body, path) = await SendCoreAsync(method, pathAndQuery, jsonBody, ct).ConfigureAwait(false);
        try
        {
            using var document = JsonDocument.Parse(body);
            return (status, document.RootElement.Clone());
        }
        catch (JsonException)
        {
            throw new WlcmApiException(method.Method, path, status, "invalid_response", null, outcomeUnknown: method != HttpMethod.Get);
        }
    }

    public async Task SendAsync(HttpMethod method, string pathAndQuery, byte[]? jsonBody, CancellationToken ct)
        => await SendCoreAsync(method, pathAndQuery, jsonBody, ct).ConfigureAwait(false);

    private async Task<(HttpStatusCode Status, byte[] Body, string Path)> SendCoreAsync(
        HttpMethod method, string pathAndQuery, byte[]? jsonBody, CancellationToken ct)
    {
        var path = PathOnly(pathAndQuery);
        var isWrite = method != HttpMethod.Get;
        var resolved = credentials();

        using var request = new HttpRequestMessage(method, new Uri(pathAndQuery, UriKind.Relative));
        request.Options.Set(WlcmRequestOptions.Credentials, resolved);
        if (isWrite)
        {
            request.Options.Set(WlcmRequestOptions.WriteGuard, new WlcmWriteGuard());
        }
        if (jsonBody is not null)
        {
            var content = new ByteArrayContent(jsonBody);
            content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
            request.Content = content;
        }
        else if (isWrite)
        {
            // An empty content, never none. When a pooled connection drops before the answer, SocketsHttpHandler sends
            // a request that has no content again on a new connection, whatever its method: a second activate or
            // refund. A request with a content, even an empty one, is not resent.
            request.Content = new ByteArrayContent([]);
        }

        var started = Stopwatch.GetTimestamp();
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested || ex is not OperationCanceledException)
        {
            // Anything but the caller's own cancellation: the HttpClient timeout, a network failure, or whatever an
            // added handler throws. The request may have left, so a write is "outcome unknown".
            WlcmLog.NoResponse(logger, method.Method, path, ex is OperationCanceledException ? "timeout" : ex.GetType().Name, ElapsedMs(started));
            throw new WlcmApiException(method.Method, path, null, null, null, isWrite, ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            var elapsed = ElapsedMs(started);
            if (response.IsSuccessStatusCode)
            {
                WlcmLog.Completed(logger, method.Method, path, (int)response.StatusCode, elapsed);
                return (response.StatusCode, body, path);
            }

            var errorCode = WlcmErrorParser.Parse(body);
            WlcmLog.Failed(logger, method.Method, path, (int)response.StatusCode, errorCode, elapsed);
            throw new WlcmApiException(
                method.Method,
                path,
                response.StatusCode,
                errorCode,
                RetryAfter(response),
                outcomeUnknown: isWrite && (int)response.StatusCode >= 500);
        }
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var header = response.Headers.RetryAfter;
        if (header?.Delta is { } delta)
        {
            return delta;
        }

        if (header?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }

        return null;
    }

    private static string PathOnly(string pathAndQuery)
    {
        var query = pathAndQuery.IndexOf('?', StringComparison.Ordinal);
        return query < 0 ? pathAndQuery : pathAndQuery[..query];
    }

    private static long ElapsedMs(long started) => (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
}
