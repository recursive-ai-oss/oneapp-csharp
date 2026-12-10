using System.Text;
using OneRender.Interaction;

namespace OneApp.Media;

/// <summary>
/// The page's media host: decides what the system can play and opens players for <c>video</c> and <c>audio</c> elements. Audio plays through OneAudio;
/// the sound of a video plays too. Video pictures are not shown yet: the element keeps its poster.
/// </summary>
internal sealed class AppMediaHost(Action<Action> post) : IMediaHost
{
    /// <summary>The players that are open, for the harness and tests.</summary>
    internal List<AudioPlayer> Players { get; } = [];

    /// <inheritdoc/>
    public MediaCanPlay CanPlayType(string type) => OnePlatform.Media.MediaCapabilities.CanPlayType(type) switch
    {
        OnePlatform.Media.MediaSupport.Probably => MediaCanPlay.Probably,
        OnePlatform.Media.MediaSupport.Maybe => MediaCanPlay.Maybe,
        _ => MediaCanPlay.No,
    };

    /// <inheritdoc/>
    public IMediaPlayer? Open(MediaPlayerRequest request)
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

        var player = new AudioPlayer(request, post, path, temporary);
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

    // file: addresses play from where they are; a data: address is written to a temporary file the player reads (the container readers want a file or a stream).
    private static string? LocalPath(string url, out bool temporary)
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
            var path = Path.Combine(Path.GetTempPath(), "oneapp-media-" + Guid.NewGuid().ToString("N") + ".bin");
            File.WriteAllBytes(path, bytes);
            temporary = true;
            return path;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : null;
    }
}
