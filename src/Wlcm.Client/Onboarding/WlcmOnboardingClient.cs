using System.Net;
using System.Text.Json;

namespace Wlcm.Onboarding;

internal sealed record OnboardingValidationResponse(bool Valid);

internal sealed record OnboardingRegisterRequest(string Name);

internal sealed record OnboardingRegisterResponse(
    long Id,
    string? Name,
    [property: System.Text.Json.Serialization.JsonRequired] string ApiKey,
    [property: System.Text.Json.Serialization.JsonRequired] string ApiSecret)
{
    // The key and the secret stay out of logs and exception texts.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append(System.Globalization.CultureInfo.InvariantCulture, $"Id = {Id}, Name = {Name}, ApiKey = ***, ApiSecret = ***");
        return true;
    }
}

/// <summary>
/// Exchanges a WLCM onboarding token for API credentials. For the onboarding tool, not for app runtime.
/// The <see cref="HttpClient.BaseAddress"/> must be set. The token travels in the query string and
/// never appears in exceptions; give it a client that does not follow redirects
/// (<c>new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })</c>), so the token goes nowhere else.
/// </summary>
public sealed class WlcmOnboardingClient(HttpClient httpClient)
{
    private const string InvalidResponse = "invalid_response";

    /// <summary>Finds the onboarding path the server accepts the token on.</summary>
    /// <returns>The first candidate path that answers <c>200</c> with <c>valid: true</c>.</returns>
    /// <exception cref="WlcmApiException">Any other answer, or no candidate exists (<c>404</c>).</exception>
    public async Task<string> ResolvePathAsync(string token, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);

        foreach (var path in WlcmPaths.OnboardingCandidates)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, WithToken(path, token));
            using var response = await SendAsync(request, "GET", path, outcomeUnknownOnFailure: false, ct).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                continue;
            }

            var body = await ReadBodyAsync(response, ct).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw Failure("GET", path, response, body);
            }

            var parsed = Deserialize(body, WlcmJsonContext.Default.OnboardingValidationResponse);
            if (parsed is null)
            {
                throw new WlcmApiException("GET", path, response.StatusCode, InvalidResponse, null, outcomeUnknown: false);
            }

            if (parsed.Valid)
            {
                return path;
            }

            throw new WlcmApiException("GET", path, response.StatusCode, "invalid_token", null, outcomeUnknown: false);
        }

        throw new WlcmApiException("GET", WlcmPaths.Onboarding, HttpStatusCode.NotFound, null, null, outcomeUnknown: false);
    }

    /// <summary>Registers the partner and returns the issued credentials.</summary>
    /// <exception cref="WlcmApiException">The call failed; <c>OutcomeUnknown</c> is set when it may have been applied.</exception>
    public async Task<WlcmOnboardingResult> RegisterAsync(string token, string name, string path, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(path);

        var payload = JsonSerializer.SerializeToUtf8Bytes(new OnboardingRegisterRequest(name), WlcmJsonContext.Default.OnboardingRegisterRequest);
        using var content = new ByteArrayContent(payload);
        content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, WithToken(path, token)) { Content = content };

        using var response = await SendAsync(request, "POST", path, outcomeUnknownOnFailure: true, ct).ConfigureAwait(false);
        var body = await ReadBodyAsync(response, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw Failure("POST", path, response, body);
        }

        var parsed = Deserialize(body, WlcmJsonContext.Default.OnboardingRegisterResponse);
        if (parsed is null || string.IsNullOrEmpty(parsed.ApiKey) || string.IsNullOrEmpty(parsed.ApiSecret))
        {
            // The partner may have been created; the secret is lost, so the outcome is unknown to the caller.
            throw new WlcmApiException("POST", path, response.StatusCode, InvalidResponse, null, outcomeUnknown: true);
        }

        // WLCM shows the secret once: an answer that carries it is never refused over the echoed name.
        return new WlcmOnboardingResult(parsed.Id, parsed.Name ?? name, new WlcmCredentials(parsed.ApiKey, parsed.ApiSecret));
    }

    private static string WithToken(string path, string token)
        => $"{path.TrimStart('/')}?token={Uri.EscapeDataString(token)}";

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, string method, string path, bool outcomeUnknownOnFailure, CancellationToken ct)
    {
        try
        {
            return await httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested || ex is not OperationCanceledException)
        {
            // Anything but the caller's own cancellation: the HttpClient timeout (it covers the buffered body too), a
            // network failure, or whatever a handler throws.
            throw new WlcmApiException(method, path, null, null, null, outcomeUnknownOnFailure, ex);
        }
    }

    private static async Task<byte[]> ReadBodyAsync(HttpResponseMessage response, CancellationToken ct)
        => await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);

    /// <summary>A non-success answer; same rule as the transport: a 5xx on a POST may have been applied.</summary>
    private static WlcmApiException Failure(string method, string path, HttpResponseMessage response, byte[] body)
    {
        var retryAfter = response.Headers.RetryAfter?.Delta;
        var outcomeUnknown = method == "POST" && (int)response.StatusCode >= 500;
        return new WlcmApiException(method, path, response.StatusCode, WlcmErrorParser.Parse(body), retryAfter, outcomeUnknown);
    }

    private static T? Deserialize<T>(byte[] body, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize(body, typeInfo);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
