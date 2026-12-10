using System.Diagnostics;
using OnePlatform.Media;
using OneRender.Interaction;

namespace OneApp.Media;

// The pictures of a video resource. A thread decodes a few frames ahead into a small queue; while playing, a timer asks the UI thread to show the newest
// frame that is due by the audio clock, so the picture follows the sound and late frames are dropped. While paused nothing runs, except to show the
// first frame after the file opened or after a seek.
internal sealed partial class AudioPlayer
{
    private const int QueueLimit = 4;

    private sealed record Picture(double Time, int Width, int Height, byte[] Rgba);

    private readonly IVideoPresenter? _presenter;
    private readonly int _key;
    private readonly Queue<Picture> _queue = new();
    private readonly ManualResetEventSlim _videoSpace = new(true);
    private Thread? _videoThread;
    private Timer? _videoTimer;
    private int _videoPeriod = 16;
    private volatile bool _videoEof;
    private volatile bool _forceFrame = true;
    private bool _silenceOnly;
    private long _shown;
    private long _dropped;

    /// <summary>Whether the resource has pictures this player decodes.</summary>
    public bool HasVideo => _videoThread is not null;

    /// <summary>Pictures shown to the page so far, for tests and the harness.</summary>
    public long FramesShown => Interlocked.Read(ref _shown);

    /// <summary>Decoded pictures that were due and replaced by a newer one before they were shown.</summary>
    public long FramesDropped => Interlocked.Read(ref _dropped);

    private void StartVideo(MediaInfo info)
    {
        if (info.Video is not { } video || _presenter is null)
        {
            return;
        }

        _videoPeriod = video.FrameRate is > 1 and < 240 ? Math.Clamp((int)(1000 / video.FrameRate), 4, 33) : 16;
        _videoThread = new Thread(VideoLoop) { IsBackground = true, Name = "oneapp-video-decode" };
        _videoThread.Start();
    }

    private void VideoLoop()
    {
        var reader = _reader!;
        var epoch = Interlocked.Read(ref _epoch);
        while (!_disposed)
        {
            if (epoch != Interlocked.Read(ref _epoch))
            {
                epoch = Interlocked.Read(ref _epoch);
            }

            bool full;
            lock (_queue)
            {
                full = _queue.Count >= QueueLimit;
            }

            if (_videoEof || full)
            {
                _videoSpace.Reset();
                try
                {
                    _videoSpace.Wait(_cts.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                continue;
            }

            VideoFrame? frame;
            bool got;
            try
            {
                lock (reader)
                {
                    if (epoch != Interlocked.Read(ref _epoch))
                    {
                        continue;
                    }

                    got = reader.TryReadVideoFrame(out frame);
                }
            }
            catch (Exception e) when (e is MediaException or ObjectDisposedException or InvalidOperationException)
            {
                if (!_disposed)
                {
                    Fail(MediaErrorCode.Decode, e.Message);
                }

                return;
            }

            if (!got || frame is null)
            {
                _videoEof = true;
                continue;
            }

            Picture picture;
            using (frame)
            {
                picture = new Picture(frame.Time.TotalSeconds, frame.Width, frame.Height, ToRgba(frame.Pixels.Span, frame.Width, frame.Height));
            }

            lock (_queue)
            {
                if (epoch != Interlocked.Read(ref _epoch))
                {
                    continue;
                }

                _queue.Enqueue(picture);
            }

            if (_forceFrame)
            {
                _post(ShowDue);
            }
        }
    }

    // The decoder's pictures are premultiplied BGRA; a video has no transparency, so only the channel order changes.
    private static byte[] ToRgba(ReadOnlySpan<byte> bgra, int width, int height)
    {
        var count = checked(width * height * 4);
        var rgba = new byte[count];
        for (var i = 0; i + 3 < count && i + 3 < bgra.Length; i += 4)
        {
            rgba[i] = bgra[i + 2];
            rgba[i + 1] = bgra[i + 1];
            rgba[i + 2] = bgra[i];
            rgba[i + 3] = 255;
        }

        return rgba;
    }

    // UI thread: shows the newest picture whose time has come by the clock; right after a seek or the first read, the first one there is.
    private void ShowDue()
    {
        if (_disposed || _presenter is null || !_ready)
        {
            return;
        }

        Picture? pick = null;
        var due = 0;
        var position = Position;
        lock (_queue)
        {
            if (_forceFrame && _queue.Count > 0)
            {
                pick = _queue.Dequeue();
                _forceFrame = false;
                due = 1;
            }

            while (_queue.Count > 0 && _queue.Peek().Time <= position + 0.002)
            {
                pick = _queue.Dequeue();
                due++;
            }
        }

        _videoSpace.Set();
        if (pick is null)
        {
            return;
        }

        if (due > 1)
        {
            Interlocked.Add(ref _dropped, due - 1);
        }

        if (_presenter.Present(_key, pick.Width, pick.Height, pick.Rgba) is { } handle)
        {
            Interlocked.Increment(ref _shown);
            _sink.Frame(handle);
        }
    }

    private void VideoPlaying(bool playing)
    {
        if (_videoThread is null)
        {
            return;
        }

        if (playing)
        {
            _videoTimer ??= new Timer(_ => _post(ShowDue), null, Timeout.Infinite, Timeout.Infinite);
            _videoTimer.Change(0, _videoPeriod);
            _videoSpace.Set();
        }
        else
        {
            _videoTimer?.Change(Timeout.Infinite, Timeout.Infinite);
        }
    }

    // Called with the epoch already moved on: what was decoded before the seek is not the picture at the new position.
    private void VideoFlush()
    {
        if (_videoThread is null)
        {
            return;
        }

        lock (_queue)
        {
            _queue.Clear();
        }

        _forceFrame = true;
    }

    private void VideoSought()
    {
        if (_videoThread is null)
        {
            return;
        }

        _videoEof = false;
        _videoSpace.Set();
    }
}
