namespace OneApp.Rendering;

/// <summary>Where one image address stands.</summary>
internal enum ImageStatus
{
    /// <summary>The picture is in the app's image set.</summary>
    Loaded,

    /// <summary>The picture is being fetched; it arrives later.</summary>
    Pending,

    /// <summary>The picture cannot be had: missing, unreadable, not an image, too large, or a scheme the app does not load.</summary>
    Failed,
}

/// <summary>
/// Loads the pictures pages name by absolute address: <c>file:</c> addresses from disk, <c>http:</c> and <c>https:</c> addresses over the network.
/// A file is read when a page first asks (local disk, bounded in size); a network picture is fetched in the background, so layout does not wait
/// for it: the page shows it as missing until it arrives, then lays out again. Each address is tried once per app: the result, a failure too, is
/// remembered.
/// </summary>
internal sealed class PageImageLoader : IDisposable
{
    /// <summary>The largest picture file read or downloaded; a bigger one counts as failed.</summary>
    public const long MaxBytes = 64L * 1024 * 1024;

    private const int MaxParallel = 8;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly PageImages _images;
    private readonly Dictionary<string, ImageStatus> _status = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _slots = new(MaxParallel);
    private Action<Action>? _post;
    private Action? _settled;
    private HttpClient? _http;

    /// <summary>Creates a loader that registers what it loads in <paramref name="images"/>.</summary>
    public PageImageLoader(PageImages images)
    {
        ArgumentNullException.ThrowIfNull(images);
        _images = images;
    }

    /// <summary>
    /// Lets the loader fetch over the network. <paramref name="post"/> runs an action on the UI thread, from any thread; <paramref name="settled"/> runs there
    /// after a fetch finished, well or not, so pages can lay out again. Without it, <c>http:</c> and <c>https:</c> addresses fail.
    /// </summary>
    public void Configure(Action<Action> post, Action settled)
    {
        _post = post;
        _settled = settled;
    }

    /// <summary>Runs an action on the UI thread from any thread; null until <see cref="Configure"/>.</summary>
    internal Action<Action>? Post => _post;

    /// <summary>The status of an absolute address, starting to load it the first time it is asked. UI thread only.</summary>
    public ImageStatus Request(string absolute)
    {
        if (_status.TryGetValue(absolute, out var known))
        {
            return known;
        }

        var status = Start(absolute);
        _status[absolute] = status;
        return status;
    }

    /// <summary>Forgets what is known about an address, so the next ask loads it again (the picture's file changed).</summary>
    public void Forget(string absolute) => _status.Remove(absolute);

    /// <summary>Stops the fetches in flight.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        _http?.Dispose();
        _slots.Dispose();
        _stop.Dispose();
    }

    private ImageStatus Start(string absolute)
    {
        if (!Uri.TryCreate(absolute, UriKind.Absolute, out var uri))
        {
            return ImageStatus.Failed;
        }

        if (uri.IsFile && !uri.IsUnc)
        {
            return Register(absolute, ReadFile(uri.LocalPath)) ? ImageStatus.Loaded : ImageStatus.Failed;
        }

        if ((uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && _post is not null && !AppNetwork.IsRefused(uri))
        {
            _ = FetchAsync(absolute, uri);
            return ImageStatus.Pending;
        }

        return ImageStatus.Failed;
    }

    private static byte[]? ReadFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length is > 0 and <= MaxBytes ? File.ReadAllBytes(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private bool Register(string absolute, byte[]? bytes)
    {
        if (bytes is null)
        {
            return false;
        }

        try
        {
            _images.Add(absolute, bytes);
            return true;
        }
        catch (AtlasAssetException)
        {
            // Damaged, not an image, too large for the atlas, or the set is full: the picture is missing, as a failed fetch is.
            return false;
        }
    }

    private async Task FetchAsync(string absolute, Uri uri)
    {
        byte[]? bytes = null;
        try
        {
            await _slots.WaitAsync(_stop.Token).ConfigureAwait(false);
            try
            {
                bytes = await DownloadAsync(uri).ConfigureAwait(false);
            }
            finally
            {
                _slots.Release();
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException or ObjectDisposedException)
        {
            bytes = null;
        }

        if (_stop.IsCancellationRequested)
        {
            return;
        }

        _post!(() =>
        {
            if (_stop.IsCancellationRequested)
            {
                return;
            }

            _status[absolute] = Register(absolute, bytes) ? ImageStatus.Loaded : ImageStatus.Failed;
            _settled?.Invoke();
        });
    }

    private async Task<byte[]?> DownloadAsync(Uri uri)
    {
        // Set once, where the client is made: HttpClient refuses a change to it after its first request.
        LazyInitializer.EnsureInitialized(ref _http, () =>
        {
            var client = AppNetwork.CreateClient(Timeout);
            client.MaxResponseContentBufferSize = MaxBytes;
            return client;
        });
        using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, _stop.Token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes)
        {
            return null;
        }

        await using var body = await response.Content.ReadAsStreamAsync(_stop.Token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int n;
        while ((n = await body.ReadAsync(chunk, _stop.Token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + n > MaxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, n);
        }

        return buffer.Length == 0 ? null : buffer.ToArray();
    }
}
