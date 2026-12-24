using System.Text;
using OneRender.Interaction;

namespace OneApp.Media;

/// <summary>
/// The page's media host: decides what the system can play and opens players for <c>video</c> and <c>audio</c> elements. Audio plays through OneAudio;
/// a video's sound plays too, and its pictures go to the page through an <see cref="IVideoPresenter"/>.
/// </summary>
internal sealed class AppMediaHost(Action<Action> post) : IMediaHost
{
    /// <summary>The players that are open, for the harness and tests.</summary>
    internal List<AudioPlayer> Players { get; } = [];

    /// <inheritdoc/>
    public MediaCanPlay CanPlayType(string type) => GpuDevices.WhileLoaderIsQuiet(() => OnePlatform.Media.MediaCapabilities.CanPlayType(type)) switch
    {
        OnePlatform.Media.MediaSupport.Probably => MediaCanPlay.Probably,
        OnePlatform.Media.MediaSupport.Maybe => MediaCanPlay.Maybe,
        _ => MediaCanPlay.No,
    };

    /// <inheritdoc/>
    public IMediaPlayer? Open(MediaPlayerRequest request) => Open(request, null, 0, 0);

    /// <summary>Opens a player whose pictures, if the resource has any, are shown through <paramref name="presenter"/> under <paramref name="key"/>.</summary>
    /// <param name="request">What the engine asks for.</param>
    /// <param name="presenter">Takes the video pictures; null shows none.</param>
    /// <param name="key">Names the element's picture to the presenter.</param>
    /// <param name="elementKey">The element's stable key in the page's document, for the harness.</param>
    /// <returns>The player.</returns>
    internal IMediaPlayer? Open(MediaPlayerRequest request, IVideoPresenter? presenter, int key, ulong elementKey)
    {
        string? path;
        var temporary = false;
        try
        {
            path = LocalPath(request.Url, out temporary);
        }
        catch (Exception e) when (e is UriFormatException or IOException)
        {
            path = null;
        }

        if (path is null)
        {
            // A network address is not fetched yet: the element reports it as an error rather than staying in "loading".
            post(() => request.Sink.Failed(MediaErrorCode.Network, "Only file: and data: addresses play."));
            return new NoPlayer();
        }

        var player = new AudioPlayer(request, post, path, temporary, presenter, key, elementKey);
        Players.Add(player);
        return new Tracked(player, this);
    }

    private sealed class Tracked(AudioPlayer inner, AppMediaHost host) : IMediaPlayer
    {
        public void Play() => inner.Play();

        public void Pause() => inner.Pause();

        public void Seek(double seconds) => inner.Seek(seconds);

        public void SetVolume(double volume) => inner.SetVolume(volume);

        public void SetMuted(bool muted) => inner.SetMuted(muted);

        public void SetPlaybackRate(double rate) => inner.SetPlaybackRate(rate);

        public void Dispose()
        {
            host.Players.Remove(inner);
            inner.Dispose();
        }
    }

    private sealed class NoPlayer : IMediaPlayer
    {
        public void Play()
        {
        }

        public void Pause()
        {
        }

        public void Seek(double seconds)
        {
        }

        public void SetVolume(double volume)
        {
        }

        public void SetMuted(bool muted)
        {
        }

        public void SetPlaybackRate(double rate)
        {
        }

        public void Dispose()
        {
        }
    }

    // Apple's decoders, and the reader of uncompressed sound, tell the container by the file's extension, so it is taken from the data: address's type.
    private static string Extension(string mediaType) => mediaType.Split(';')[0].Trim().ToLowerInvariant() switch
    {
        "audio/wav" or "audio/wave" or "audio/x-wav" or "audio/vnd.wave" => ".wav",
        "audio/aiff" or "audio/x-aiff" => ".aiff",
        "audio/x-caf" => ".caf",
        "audio/mpeg" or "audio/mp3" => ".mp3",
        "audio/aac" => ".aac",
        "audio/mp4" or "audio/x-m4a" => ".m4a",
        "video/mp4" => ".mp4",
        "video/quicktime" => ".mov",
        "audio/flac" or "audio/x-flac" => ".flac",
        "audio/ogg" or "video/ogg" or "application/ogg" => ".ogg",
        "audio/webm" or "video/webm" => ".webm",
        _ => ".bin",
    };

    // file: addresses play from where they are; a data: address is written to a temporary file the player reads (the container readers want a file or a stream).
    internal static string? LocalPath(string url, out bool temporary)
    {
        temporary = false;
        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var comma = url.IndexOf(',', StringComparison.Ordinal);
            if (comma < 0 || comma > 4096)
            {
                return null;
            }

            var bytes = url[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase)
                ? Convert.FromBase64String(url[(comma + 1)..])
                : Encoding.Latin1.GetBytes(Uri.UnescapeDataString(url[(comma + 1)..]));
            var path = Path.Combine(Path.GetTempPath(), "oneapp-media-" + Guid.NewGuid().ToString("N") + Extension(url[5..comma]));
            File.WriteAllBytes(path, bytes);
            temporary = true;
            return path;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : null;
    }
}

/// <summary>Where a player shows the pictures of a video: the page of the window the element is in.</summary>
internal interface IVideoPresenter
{
    /// <summary>Makes the pixels the element's current picture and returns the handle the display list draws. UI thread.</summary>
    /// <param name="key">The player's key.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="rgba">Straight-alpha RGBA, handed over (not changed afterwards).</param>
    /// <returns>The handle, or null when the picture cannot be shown.</returns>
    OneRender.Painting.ImageHandle? Present(int key, int width, int height, byte[] rgba);
}
