using System.Diagnostics;
using System.Net;
using System.Text;

namespace Wlcm.Client.Tests.Support;

public sealed record RecordedRequest(
    HttpMethod Method,
    Uri Uri,
    IReadOnlyDictionary<string, string> Headers,
    byte[] Body);

public sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _responses = new();
    private readonly List<RecordedRequest> _requests = [];

    public IReadOnlyList<RecordedRequest> Requests => _requests;

    public void Enqueue(HttpStatusCode status, string? json = null, Action<HttpResponseMessage>? configure = null)
        => _responses.Enqueue((_, _) =>
        {
            var response = new HttpResponseMessage(status);
            if (json is not null)
            {
                response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            configure?.Invoke(response);
            return Task.FromResult(response);
        });

    public void EnqueueException(Exception ex)
        => _responses.Enqueue((_, _) => throw ex);

    /// <summary>The next request gets no answer: it waits until its token is cancelled.</summary>
    public void EnqueueNoAnswer()
        => _responses.Enqueue(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new UnreachableException();
        });

    public HttpClient CreateClient(Uri baseAddress)
        => new(this, disposeHandler: false) { BaseAddress = baseAddress };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in request.Headers)
        {
            headers[header.Key] = string.Join(",", header.Value);
        }

        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        if (request.Content is not null)
        {
            foreach (var header in request.Content.Headers)
            {
                headers[header.Key] = string.Join(",", header.Value);
            }
        }

        _requests.Add(new RecordedRequest(request.Method, request.RequestUri!, headers, body));

        if (_responses.Count == 0)
        {
            throw new InvalidOperationException("FakeHttpHandler: no response enqueued.");
        }

        return await _responses.Dequeue()(request, cancellationToken);
    }
}
