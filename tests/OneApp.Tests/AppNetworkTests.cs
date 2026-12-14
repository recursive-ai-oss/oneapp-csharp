using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OneApp.Tests;

public sealed class AppNetworkTests
{
    // A one-purpose web server on loopback: answers each request with the next canned reply and counts the connections it saw.
    private sealed class Server : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly Task _loop;
        private readonly Func<string, string> _reply;

        public Server(Func<string, string> reply)
        {
            _reply = reply;
            _listener.Start();
            _loop = Task.Run(Serve);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public int Requests;

        private async Task Serve()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    var stream = client.GetStream();
                    var buffer = new byte[4096];
                    var n = await stream.ReadAsync(buffer);
                    var line = Encoding.ASCII.GetString(buffer, 0, n).Split('\r')[0];
                    Interlocked.Increment(ref Requests);
                    var body = _reply(line.Split(' ')[1]);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(body));
                }
            }
            catch (Exception e) when (e is ObjectDisposedException or SocketException or IOException or InvalidOperationException)
            {
                // Stopped.
            }
        }

        public void Dispose()
        {
            _listener.Stop();
            _loop.Wait(2000);
        }
    }

    private static HttpClient Client(bool secure) => new(AppNetwork.HandlerFor(secure), disposeHandler: true) { Timeout = TimeSpan.FromSeconds(10) };

    private static string Ok(string body) => $"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";

    [Theory]
    [InlineData("http://10.0.2.2:5190/x", "10.0.2.2:5190", false)]
    [InlineData("http://example.com/x", "EXAMPLE.com:80", false)]
    [InlineData("https://example.com/x", "example.com", false)]
    [InlineData("http://10.0.2.2:5190/x", "other.example", true)]
    [InlineData("http://example.com/x", "example.com:8080", true)]
    public void AHostHeaderDiffersOnlyWhenItNamesAnotherAuthority(string url, string host, bool differs) =>
        Assert.Equal(differs, AppNetwork.HostDiffers(host, new Uri(url)));

    [Fact]
    public async Task OnAndroidAHostThatIsNotTheAddressFailsAndTheAddressesOwnHostGoesThrough()
    {
        using var server = new Server(_ => Ok("hello"));
        using var client = new HttpClient(AppNetwork.HandlerFor(secureConnections: true, android: true), disposeHandler: true) { Timeout = TimeSpan.FromSeconds(10) };
        var url = $"http://127.0.0.1:{server.Port}/";
        using var other = new HttpRequestMessage(HttpMethod.Get, url);
        other.Headers.Host = "other.example";
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(other, TestContext.Current.CancellationToken));
        Assert.Contains("Host header 'other.example'", e.Message, StringComparison.Ordinal);
        Assert.Equal(0, server.Requests);

        client.DefaultRequestHeaders.Host = $"127.0.0.1:{server.Port}";
        Assert.Equal("hello", await client.GetStringAsync(url, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WithoutTlsAnHttpsRequestFailsAtOnceWithATypedError()
    {
        using var client = Client(secure: false);
        // Nothing listens here: reaching the network would be a different error and, on the phone this guards, the end of the process.
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://127.0.0.1:1/x", TestContext.Current.CancellationToken));
        Assert.Contains("https is not available", e.Message);
    }

    [Fact]
    public async Task WithoutTlsPlainHttpWorks()
    {
        using var server = new Server(_ => Ok("hello"));
        using var client = Client(secure: false);
        Assert.Equal("hello", await client.GetStringAsync($"http://127.0.0.1:{server.Port}/a", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WithoutTlsARedirectWithinHttpIsFollowed()
    {
        using var server = new Server(path => path == "/a" ? "HTTP/1.1 302 Found\r\nLocation: /b\r\nContent-Length: 0\r\nConnection: close\r\n\r\n" : Ok("there"));
        using var client = Client(secure: false);
        Assert.Equal("there", await client.GetStringAsync($"http://127.0.0.1:{server.Port}/a", TestContext.Current.CancellationToken));
        Assert.Equal(2, server.Requests);
    }

    [Fact]
    public async Task WithoutTlsARedirectToHttpsIsRefusedNotFollowed()
    {
        using var server = new Server(_ => "HTTP/1.1 301 Moved Permanently\r\nLocation: https://127.0.0.1:1/z\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        using var client = Client(secure: false);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync($"http://127.0.0.1:{server.Port}/a", TestContext.Current.CancellationToken));
        Assert.Equal(1, server.Requests);
    }

    [Fact]
    public async Task WithoutTlsARedirectLoopStopsAtTheLimit()
    {
        using var server = new Server(_ => "HTTP/1.1 302 Found\r\nLocation: /again\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        using var client = Client(secure: false);
        using var response = await client.GetAsync($"http://127.0.0.1:{server.Port}/a", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal(11, server.Requests);
    }

    [Fact]
    public void SecureConnectionsAreAvailableOffAndroid()
    {
        Assert.Equal(!OnePlatform.RunningOn.Android, AppNetwork.SecureConnections);
        using var client = AppNetwork.CreateClient(TimeSpan.FromSeconds(5));
        Assert.Equal(TimeSpan.FromSeconds(5), client.Timeout);
    }
}
