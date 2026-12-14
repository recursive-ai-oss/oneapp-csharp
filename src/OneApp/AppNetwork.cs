using System.Net;

namespace OneApp;

/// <summary>
/// Network access for an app, and what to use on a phone.
/// </summary>
/// <remarks>
/// <para>
/// A phone app is a NativeAOT library the system loads. Android's C library has no OpenSSL, and the .NET class library's TLS and
/// random-number code binds to OpenSSL on every Linux-family system, so on Android the first <c>https:</c> connection made through a plain
/// <see cref="HttpClient"/> (and the first <see cref="System.Security.Cryptography.RandomNumberGenerator"/> call) does not throw: it aborts the process.
/// Use <see cref="CreateClient"/> or <see cref="CreateHandler"/> in code that runs on a phone: they behave as <see cref="HttpClient"/> does everywhere
/// <see cref="SecureConnections"/> is true, and where it is false an <c>https:</c> request (a redirect to one included) fails with an
/// <see cref="HttpRequestException"/> before any connection is tried, so the app can say so instead of dying. Plain <c>http:</c> works everywhere, except that Android blocks it unless the app allows it (<c>OneAppAndroidCleartext</c>). A <c>Host</c> header that differs from the address cannot be sent on Android and fails with an <see cref="HttpRequestException"/>.
/// </para>
/// <para>
/// The pictures and documents a page names by <c>https:</c> address go through the same rule: on a phone without a TLS route they are shown as missing.
/// </para>
/// </remarks>
public static class AppNetwork
{
    private const int MaxRedirects = 10;

    /// <summary>
    /// True when this process can make <c>https:</c> connections: on Windows, macOS, Linux and iOS always; on Android only when the platform package
    /// provides a TLS route: the package's activity class with its network hooks, which any app started the usual way has. A false answer on Android means the app runs on an activity class without them. Safe to read from any thread.
    /// </summary>
    public static bool SecureConnections => OnePlatform.Network.PlatformHttp.IsAvailable;

    /// <summary>
    /// A message handler for <see cref="HttpClient"/> that is safe on every platform: where <see cref="SecureConnections"/> is false it refuses
    /// <c>https:</c> requests with an <see cref="HttpRequestException"/> instead of reaching the TLS code that would abort the process. Redirects are
    /// followed here (at most 10), and each hop is checked.
    /// </summary>
    /// <returns>A new handler the caller owns; disposing the client that wraps it disposes it. Any thread.</returns>
    public static HttpMessageHandler CreateHandler() => HandlerFor(SecureConnections);

    // The switch is a parameter so tests can run the guarded handler on a desktop.
    internal static HttpMessageHandler HandlerFor(bool secureConnections) => HandlerFor(secureConnections, OnePlatform.RunningOn.Android);

    internal static HttpMessageHandler HandlerFor(bool secureConnections, bool android) =>
        !secureConnections ? new GuardedHandler()
        : android ? new HostHeaderGuard(OnePlatform.Network.PlatformHttp.CreateHandler())
        : OnePlatform.Network.PlatformHttp.CreateHandler();

    /// <summary>A new <see cref="HttpClient"/> over <see cref="CreateHandler"/>.</summary>
    /// <param name="timeout">How long a request may take in all; null keeps <see cref="HttpClient"/>'s 100 seconds.</param>
    /// <returns>A client the caller disposes. Any thread.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is zero, negative or too large for <see cref="HttpClient.Timeout"/>.</exception>
    public static HttpClient CreateClient(TimeSpan? timeout = null)
    {
        var client = new HttpClient(CreateHandler(), disposeHandler: true);
        if (timeout is { } t)
        {
            client.Timeout = t;
        }

        return client;
    }

    /// <summary>
    /// True when <paramref name="host"/> (a <c>Host</c> header value) names another authority than <paramref name="address"/>, the default port of a scheme counting as given.
    /// </summary>
    internal static bool HostDiffers(string? host, Uri address)
    {
        if (string.IsNullOrEmpty(host) || !Uri.TryCreate(address.Scheme + "://" + host, UriKind.Absolute, out var named))
        {
            return !string.IsNullOrEmpty(host);
        }

        return !string.Equals(named.Host, address.Host, StringComparison.OrdinalIgnoreCase) || named.Port != address.Port;
    }

    /// <summary>
    /// Android's <c>HttpURLConnection</c> path sets the <c>Host</c> header from the address itself, and the platform layer does not pass a caller's value on, so a
    /// <c>Host</c> naming another authority would be dropped without a word and the server would see the address. That is refused instead.
    /// </summary>
    private sealed class HostHeaderGuard(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri is { IsAbsoluteUri: true } uri && HostDiffers(request.Headers.Host, uri))
            {
                throw new HttpRequestException(
                    $"The Host header '{request.Headers.Host}' differs from the address '{uri.Authority}', and Android's HTTP stack sets Host from the address: it cannot be changed there. " +
                    "Request the host you mean by its address, or have the server accept the address's authority.");
            }

            return base.SendAsync(request, cancellationToken);
        }
    }

    /// <summary>True for an <c>https:</c> address that this process cannot connect to (see <see cref="SecureConnections"/>).</summary>
    internal static bool IsRefused(Uri? address) => !SecureConnections && IsHttps(address);

    private static bool IsHttps(Uri? address) => address is { IsAbsoluteUri: true } && address.Scheme == Uri.UriSchemeHttps;

    /// <summary>Why a secure address cannot be reached here, for the exception and the page's diagnostics.</summary>
    internal const string NoTlsMessage =
        "https is not available on this system: the app's Android activity class lacks the network hooks that give a NativeAOT app a TLS route. Use an http address, or build the app with the package's activity class.";

    /// <summary>
    /// <see cref="SocketsHttpHandler"/> without the part that needs TLS. Redirects are followed here, so a redirect to https is refused like a request to it.
    /// </summary>
    private sealed class GuardedHandler : HttpMessageHandler
    {
        private readonly SocketsHttpHandler _inner = new() { AllowAutoRedirect = false };
        private readonly HttpMessageInvoker _invoker;

        public GuardedHandler() => _invoker = new HttpMessageInvoker(_inner, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            for (var hops = 0; ; hops++)
            {
                if (IsHttps(request.RequestUri))
                {
                    throw new HttpRequestException(NoTlsMessage);
                }

                var response = await _invoker.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (!IsRedirect(response.StatusCode) || response.Headers.Location is not { } location || hops >= MaxRedirects)
                {
                    return response;
                }

                var target = location.IsAbsoluteUri ? location : new Uri(request.RequestUri!, location);
                response.Dispose();
                var next = new HttpRequestMessage(request.Method, target);
                if (response.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.MovedPermanently)
                {
                    // As browsers and HttpClient do: the redirected request is a GET without the body.
                    next.Method = request.Method == HttpMethod.Head ? HttpMethod.Head : HttpMethod.Get;
                }
                else if (request.Content is not null)
                {
                    next.Content = request.Content;
                }

                foreach (var header in request.Headers)
                {
                    // The credentials stay with the first host.
                    if (header.Key != "Authorization" || request.RequestUri!.Host == target.Host)
                    {
                        next.Headers.TryAddWithoutValidation(header.Key, header.Value);
                    }
                }

                request = next;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _invoker.Dispose();
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }

        private static bool IsRedirect(HttpStatusCode code) =>
            code is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;
    }
}
