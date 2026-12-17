using System.Net;

namespace Wlcm;

/// <summary>A WLCM call failed. Carries no request or response body and no query string.</summary>
public sealed class WlcmApiException : Exception
{
    internal WlcmApiException(
        string method,
        string path,
        HttpStatusCode? statusCode,
        string? errorCode,
        TimeSpan? retryAfter,
        bool outcomeUnknown,
        Exception? inner = null)
        : base(BuildMessage(method, path, statusCode, errorCode), inner)
    {
        Method = method;
        Path = path;
        StatusCode = statusCode;
        ErrorCode = errorCode;
        RetryAfter = retryAfter;
        OutcomeUnknown = outcomeUnknown;
    }

    /// <summary>HTTP status, or <c>null</c> when no response arrived.</summary>
    public HttpStatusCode? StatusCode { get; }

    /// <summary>Machine-readable error code from the response, if any.</summary>
    public string? ErrorCode { get; }

    /// <summary>Server-suggested delay before retrying, if any.</summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>
    /// <c>true</c> when a write may have been applied although no usable response arrived: a timeout, a network
    /// error, a 5xx on a POST, or a 2xx whose body could not be read. Check the resulting state before repeating it.
    /// </summary>
    /// <remarks>
    /// A write cancelled through its <see cref="CancellationToken"/> throws <see cref="OperationCanceledException"/>
    /// instead of this exception, and its outcome is unknown in exactly the same way: the request may already have
    /// reached WLCM. Do not pass an HTTP request-abort token (<c>HttpContext.RequestAborted</c>) to money-moving calls.
    /// </remarks>
    public bool OutcomeUnknown { get; }

    /// <summary>HTTP method of the failed call.</summary>
    public string Method { get; }

    /// <summary>Request path without the query string.</summary>
    public string Path { get; }

    private static string BuildMessage(string method, string path, HttpStatusCode? statusCode, string? errorCode)
    {
        var status = statusCode is { } code ? ((int)code).ToString(System.Globalization.CultureInfo.InvariantCulture) : "no response";
        return $"WLCM {method} {path} failed: {status}{(errorCode is null ? "" : " " + errorCode)}";
    }
}
