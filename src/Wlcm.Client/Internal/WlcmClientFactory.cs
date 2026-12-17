using Microsoft.Extensions.Logging;

namespace Wlcm;

internal sealed class WlcmClientFactory(IHttpClientFactory httpClientFactory, ILoggerFactory loggerFactory) : IWlcmClientFactory
{
    public IWlcmClient Create(WlcmCredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (string.IsNullOrEmpty(credentials.ApiKey) || string.IsNullOrEmpty(credentials.ApiSecret))
        {
            throw new ArgumentException("The API key and the API secret must both be set.", nameof(credentials));
        }

        if (!WlcmCredentials.IsToken(credentials.ApiKey) || !WlcmCredentials.IsToken(credentials.ApiSecret))
        {
            throw new ArgumentException($"The API key and the API secret {WlcmCredentials.TokenRule}.", nameof(credentials));
        }

        var http = httpClientFactory.CreateClient(WlcmServiceCollectionExtensions.HttpClientName);
        return new WlcmClient(new WlcmTransport(http, () => credentials, loggerFactory.CreateLogger(WlcmServiceCollectionExtensions.LogCategory)));
    }
}
