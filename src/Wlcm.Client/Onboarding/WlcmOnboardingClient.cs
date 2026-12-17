using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Wlcm.Onboarding;

internal sealed record OnboardingValidationResponse(bool Valid);

internal sealed record OnboardingRegisterRequest(string Name);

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

        // The partner may have been created; without the secret the outcome is unknown to the caller.
        return ReadRegistration(body, name)
            ?? throw new WlcmApiException("POST", path, response.StatusCode, InvalidResponse, null, outcomeUnknown: true);
    }

    /// <summary>
    /// Reads the registration answer by hand. WLCM shows the secret once, so only the key and the secret decide:
    /// an id or a name that is missing or has another shape never costs the credentials.
    /// </summary>
    private static WlcmOnboardingResult? ReadRegistration(byte[] body, string requestedName)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Text(root, "api_key") is not { } apiKey
                || Text(root, "api_secret") is not { } apiSecret)
            {
                return null;
            }

            long? id = root.TryGetProperty("id", out var idElement)
                ? idElement.ValueKind switch
                {
                    JsonValueKind.Number when idElement.TryGetInt64(out var number) => number,
                    JsonValueKind.String when long.TryParse(idElement.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) => number,
                    _ => null,
                }
                : null;
            return new WlcmOnboardingResult(id, Text(root, "name") ?? requestedName, new WlcmCredentials(apiKey, apiSecret));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // Not JSON, or a string that is not valid text.
            return null;
        }
    }

    /// <summary>A non-empty string property, or <see langword="null"/>.</summary>
    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : null;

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
