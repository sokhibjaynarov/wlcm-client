using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Wlcm.Client.Tests;

/// <summary>
/// What the HTTP stack itself does when a pooled connection dies before the answer: <see cref="SocketsHttpHandler"/>
/// sends a request that has no content again on a new connection, whatever its method. A write must never take that
/// path: the first copy may already have been applied.
/// </summary>
public class ConnectionDropTests
{
    // One body that reads both as a partner and as a subscription.
    private const string Json =
        """{"id":9,"name":"Preppa","partner_id":3,"external_order_id":"sub-1","external_user_id":"cook-7","amount":99000,"status":"active"}""";

    [Fact]
    public async Task WriteWithoutABody_ConnectionDroppedBeforeTheAnswer_IsNotSentAgain()
    {
        await using var server = new DroppingServer(Json);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWlcm(o => { o.ApiKey = "k1"; o.ApiSecret = "s1"; })
            .ConfigureHttpClient(c => c.BaseAddress = new Uri($"http://127.0.0.1:{server.Port}/"));
        await using var sp = services.BuildServiceProvider();
        var client = sp.GetRequiredService<IWlcmClient>();

        // Opens the connection that the write below reuses.
        await client.Partner.GetMeAsync(TestContext.Current.CancellationToken);

        var ex = await Assert.ThrowsAsync<WlcmApiException>(
            () => client.Subscriptions.ActivateAsync(9, TestContext.Current.CancellationToken));

        Assert.True(ex.OutcomeUnknown);
        Assert.Equal(1, server.WritesReceived);
    }

    /// <summary>
    /// A loopback HTTP/1.1 server. It answers every GET; the first write it reads gets no answer, only a closed
    /// connection. Any later write (a resend) is counted and answered.
    /// </summary>
    private sealed class DroppingServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly byte[] _answer;
        private readonly Task _loop;
        private int _writes;

        public DroppingServer(string json)
        {
            var body = Encoding.UTF8.GetBytes(json);
            _answer =
            [
                .. Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\n\r\n"),
                .. body,
            ];
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _loop = RunAsync();
        }

        public int Port { get; }

        public int WritesReceived => Volatile.Read(ref _writes);

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Stop();
            await _loop;
            _stop.Dispose();
        }

        private async Task RunAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    using var connection = await _listener.AcceptTcpClientAsync(_stop.Token);
                    var stream = connection.GetStream();
                    while (await ReadMethodAsync(stream) is { } method)
                    {
                        if (method != "GET" && Interlocked.Increment(ref _writes) == 1)
                        {
                            // Read, then gone: the client cannot tell whether the write was applied.
                            break;
                        }

                        await stream.WriteAsync(_answer, _stop.Token);
                    }
                }
                catch (Exception e) when (e is OperationCanceledException or SocketException or IOException or ObjectDisposedException)
                {
                    // A connection the client closed, or the test is over.
                }
            }
        }

        /// <summary>Reads one request (none of them has a body); null when the client closed the connection.</summary>
        private async Task<string?> ReadMethodAsync(NetworkStream stream)
        {
            var buffer = new byte[8192];
            var length = 0;
            while (true)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(length), _stop.Token);
                if (read == 0)
                {
                    return null;
                }

                length += read;
                var text = Encoding.ASCII.GetString(buffer, 0, length);
                if (text.Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    return text[..text.IndexOf(' ', StringComparison.Ordinal)];
                }
            }
        }
    }
}
