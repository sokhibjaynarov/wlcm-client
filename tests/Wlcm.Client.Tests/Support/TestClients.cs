using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Wlcm.Client.Tests.Support;

internal static class TestClients
{
    public static IWlcmClient Create(
        FakeHttpHandler handler,
        TimeProvider? time = null,
        WlcmCredentials? credentials = null,
        ILogger? logger = null,
        TimeSpan? timeout = null)
    {
        var creds = credentials ?? new WlcmCredentials("k1", "s1");
        var signing = new WlcmSigningHandler(time ?? TimeProvider.System) { InnerHandler = handler };
        var http = new HttpClient(signing, disposeHandler: false)
        {
            BaseAddress = new Uri("https://apidev.wlcm.uz/"),
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
        };
        return new WlcmClient(new WlcmTransport(http, () => creds, logger ?? NullLogger.Instance));
    }
}
