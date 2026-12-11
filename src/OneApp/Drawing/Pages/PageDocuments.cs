using System.Text;
using OneRender.Painting;
using OneRender.Style;
using OneRender.Tree;

namespace OneApp.Rendering;

/// <summary>
/// The resource lookups a page's engine makes: the natural size of images (<see cref="PageImageSizes"/>) and the HTML documents that <c>iframe</c>, <c>object</c>
/// and <c>embed</c> show. A local document is read when the engine asks; a network one is fetched in the background and the page lays out again when it
/// arrives, so layout never waits for the network. Each address is tried once per window.
/// </summary>
internal sealed class PageDocuments(IResourceResolver? sizes, string? baseUrl, Func<string, byte[]?>? files, Func<DocumentRequest, DocumentAnswer>? policy, IReadOnlyList<IDocumentConverter>? converters, Action<Action>? post, Action? arrived) : IResourceResolver
{
    private const int MaxBytes = 8 * 1024 * 1024;
    private const long MaxConverterBytes = 256L * 1024 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, string?> _known = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    // One client for the app: the fetches end by themselves at the timeout, and a stopped set ignores what arrives.
    private static readonly Lazy<HttpClient> Http = new(() =>
    {
        var client = AppNetwork.CreateClient(Timeout);
        client.MaxResponseContentBufferSize = MaxConverterBytes;
        return client;
    });

    private volatile bool _stopped;
    private readonly List<string> _arrived = [];

    // The most bytes any document may have: HTML is held to MaxBytes, the other kinds to what the converter that reads them asks for.
    private long ReadLimit => converters is { Count: > 0 } ? Math.Clamp(converters.Max(c => c.MaxBytes), MaxBytes, MaxConverterBytes) : MaxBytes;

    /// <summary>The addresses of the network documents that arrived since the last call.</summary>
    public string[] TakeArrived()
    {
        var addresses = _arrived.ToArray();
        _arrived.Clear();
        return addresses;
    }

    public bool TryGetNaturalSize(ReplacedKind kind, ReadOnlySpan<char> source, out double width, out double height)
    {
        width = height = 0;
        return sizes is not null && sizes.TryGetNaturalSize(kind, source, out width, out height);
    }

    public bool TryGetNaturalRatio(ReplacedKind kind, ReadOnlySpan<char> source, out double ratio)
    {
        ratio = 0;
        return sizes is not null && sizes.TryGetNaturalRatio(kind, source, out ratio);
    }

    public bool TryGetDocument(string address, out string? html)
    {
        html = null;
        if (_known.TryGetValue(address, out var cached))
        {
            html = cached;
            return cached is not null;
        }

        if (_pending.Contains(address))
        {
            return false;
        }

        DocumentAnswer answer;
        try
        {
            answer = policy?.Invoke(new DocumentRequest(address, baseUrl)) ?? DocumentAnswer.Default;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // An app's hook that throws refuses the document, as a failed fetch does.
            answer = DocumentAnswer.Deny;
        }

        if (answer.Access == DocumentAccess.Supply && answer.Html is { } supplied)
        {
            _known[address] = supplied;
            html = supplied;
            return true;
        }

        if (answer.Access == DocumentAccess.Deny || !Uri.TryCreate(address, UriKind.Absolute, out var uri))
        {
            _known[address] = null;
            return false;
        }

        if (uri.IsFile)
        {
            var bytes = answer.Access == DocumentAccess.Allow ? ReadAnyFile(uri, ReadLimit) : files?.Invoke(address);
            return Settle(address, bytes, out html);
        }

        if (answer.Access == DocumentAccess.Allow && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && post is not null && !AppNetwork.IsRefused(uri))
        {
            _pending.Add(address);
            _ = FetchAsync(address, uri);
            return false;
        }

        _known[address] = null;
        return false;
    }

    public void Stop()
    {
        _stopped = true;
    }

    private bool Settle(string address, byte[]? bytes, out string? html)
    {
        html = bytes is null ? null : ToHtml(bytes, address) ?? Decode(bytes);
        _known[address] = html;
        return html is not null;
    }

    private string? ToHtml(byte[] bytes, string address)
    {
        if (converters is null)
        {
            return null;
        }

        foreach (var converter in converters)
        {
            if (bytes.Length == 0 || bytes.Length > converter.MaxBytes)
            {
                continue;
            }

            try
            {
                if (converter.ToHtml(bytes, address) is { } made)
                {
                    return made;
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // A converter that fails refuses the document, as a failed fetch does.
            }
        }

        return null;
    }

    private static string? Decode(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > MaxBytes || Array.IndexOf(bytes, (byte)0) >= 0)
        {
            return null;
        }

        var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
    }

    private static byte[]? ReadAnyFile(Uri uri, long limit)
    {
        try
        {
            var info = new FileInfo(uri.LocalPath);
            return info.Exists && info.Length <= limit ? File.ReadAllBytes(info.FullName) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private async Task FetchAsync(string address, Uri uri)
    {
        byte[]? bytes = null;
        try
        {
            using var response = await Http.Value.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (response.IsSuccessStatusCode && response.Content.Headers.ContentLength is null or <= MaxConverterBytes)
            {
                bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException or ObjectDisposedException)
        {
            bytes = null;
        }

        if (_stopped)
        {
            return;
        }

        // A converter may take a while (a PDF's pages are drawn): it runs here, off the UI thread, and the loop only receives the result.
        var made = bytes is null ? null : ToHtml(bytes, address) ?? Decode(bytes);
        post!(() =>
        {
            if (_stopped)
            {
                return;
            }

            _pending.Remove(address);
            _known[address] = made;
            if (_known[address] is not null)
            {
                _arrived.Add(address);
            }

            arrived?.Invoke();
        });
    }
}
