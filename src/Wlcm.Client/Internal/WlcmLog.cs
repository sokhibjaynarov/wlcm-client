using Microsoft.Extensions.Logging;

namespace Wlcm;

/// <summary>Package log lines: method, path without query, status, duration. Never a body, header or query.</summary>
internal static partial class WlcmLog
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "WLCM {Method} {Path} -> {Status} in {ElapsedMs} ms")]
    public static partial void Completed(ILogger logger, string method, string path, int status, long elapsedMs);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "WLCM {Method} {Path} -> {Status} {ErrorCode} in {ElapsedMs} ms")]
    public static partial void Failed(ILogger logger, string method, string path, int status, string? errorCode, long elapsedMs);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "WLCM {Method} {Path} got no response ({Reason}) in {ElapsedMs} ms")]
    public static partial void NoResponse(ILogger logger, string method, string path, string reason, long elapsedMs);
}
