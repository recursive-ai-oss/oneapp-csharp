namespace OneApp.Browser;

/// <summary>
/// How an app talks HTTP to the page that hosts it. The default, <see cref="BrowserHost.Fetch"/>, is the browser's <c>fetch</c> with
/// credentials included; a host page can supply its own (for example one that adds the signed-in user's headers) when it boots the
/// bridge. Components use this instead of <c>HttpClient</c>, which on <c>browser-wasm</c> cannot be told how to authenticate.
/// </summary>
public interface IHostFetch
{
    /// <summary>Sends one request and returns the response whatever its status.</summary>
    /// <param name="request">The request. A relative URL is resolved against the page.</param>
    /// <param name="cancellationToken">Cancels waiting for the response; the request itself may still reach the server.</param>
    /// <returns>The response. A non-2xx status is a normal result; see <see cref="HostResponse.IsSuccess"/>.</returns>
    /// <exception cref="HostFetchException">The request could not be made at all (network failure, blocked by the page).</exception>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<HostResponse> SendAsync(HostRequest request, CancellationToken cancellationToken = default);
}

/// <summary>A request for <see cref="IHostFetch"/>. The body is text (UTF-8); binary bodies are not supported.</summary>
/// <param name="Method">The HTTP method, such as <c>GET</c> or <c>POST</c>.</param>
/// <param name="Url">An absolute URL, or one relative to the page.</param>
public sealed record HostRequest(string Method, string Url)
{
    /// <summary>Extra request headers. The host adds its own credentials headers; a header set here wins.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    /// <summary>The request body, or <see langword="null"/> for none.</summary>
    public string? Body { get; init; }
}

/// <summary>A response from <see cref="IHostFetch"/>, with the body read as text.</summary>
/// <param name="Status">The HTTP status code.</param>
/// <param name="StatusText">The reason phrase, possibly empty.</param>
/// <param name="Body">The body decoded as UTF-8 text.</param>
public sealed record HostResponse(int Status, string StatusText, string Body)
{
    /// <summary>Response headers by lower-case name; repeated headers are joined with a comma.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    /// <summary><see langword="true"/> for a status from 200 to 299.</summary>
    public bool IsSuccess => Status is >= 200 and <= 299;
}

/// <summary>A request that could not be made, or a response that was not what the caller needed.</summary>
public sealed class HostFetchException : Exception
{
    /// <summary>Creates the exception for a failure before any response arrived.</summary>
    /// <param name="message">What went wrong.</param>
    public HostFetchException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception for a non-success response.</summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="response">The response that was received.</param>
    public HostFetchException(string message, HostResponse response) : base(message) => Response = response;

    /// <summary>The response, or <see langword="null"/> when none arrived.</summary>
    public HostResponse? Response { get; }
}
