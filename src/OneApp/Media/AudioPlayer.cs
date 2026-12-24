using System.Diagnostics;
using OnePlatform.Media;
using OneAudio.Devices;
using OneRender.Interaction;

namespace OneApp.Media;

/// <summary>
/// Plays the audio of one media resource for a <c>video</c> or <c>audio</c> element: OneMedia reads the container, OneAudio decodes it, a thread keeps a ring of
/// decoded frames ahead of the output, and the output (the system's device, or a silent clock when the machine has none) drains the ring. The playback
/// position is the frames the output consumed, so it never runs ahead of what is heard. Every call into the engine's sink is made on the UI thread.
/// </summary>
internal sealed partial class AudioPlayer : IMediaPlayer
{
    private const int RingSeconds = 2;
    private const int BlockFrames = 2048;

    private readonly MediaSink _sink;
    private readonly Action<Action> _post;
    private readonly bool _isVideo;
    private readonly object _gate = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly ManualResetEventSlim _space = new(true);
    private readonly ManualResetEventSlim _silentWake = new(false);
    private readonly string _label;

    private MediaReader? _reader;
    private readonly object _lifecycle = new();
    private readonly string? _temporary;
    private AudioOutputDevice? _device;
    private Thread? _decodeThread;
    private Thread? _silentThread;
    private Timer? _ticker;
    private float[] _ring = [];
    private long _writeAt;
    private long _readAt;
    private int _channels;
    private int _rate;
    private double _duration;
    private double _baseSeconds;
    private long _playedFrames;
    private long _epoch;
    private volatile bool _eof;
    private volatile bool _disposed;
    private volatile bool _playing;
    private volatile bool _ready;
    private bool _endedSent;
    private double _speed = 1;
    private float _volume = 1;
    private bool _muted;
    private bool _wantPlay;
    private double _pendingSeek = -1;

    public AudioPlayer(MediaPlayerRequest request, Action<Action> post, string path, bool temporary, IVideoPresenter? presenter = null, int key = 0, ulong elementKey = 0)
    {
        _presenter = presenter;
        Element = request.Element;
        ElementKey = elementKey;
        _key = key;
        _temporary = temporary ? path : null;
        _sink = request.Sink;
        _post = post;
        _isVideo = request.IsVideo;
        _label = request.Url;
        _ = Task.Run(() => OpenAsync(path), _cts.Token);
    }

    /// <summary>Where the player stands, in seconds. Safe from any thread.</summary>
    public double Position
    {
        get
        {
            lock (_gate)
            {
                return Math.Min(_duration > 0 ? _duration : double.MaxValue, _baseSeconds + (_rate > 0 ? _playedFrames * _speed / _rate : 0));
            }
        }
    }

    /// <summary>The page element this player plays for.</summary>
    public RecursiveAI.OneHtml.Node Element { get; }

    /// <summary>A key of the element that stays the same across the page's snapshots (<c>MutableNode.Key</c>); 0 when unknown.</summary>
    public ulong ElementKey { get; }

    /// <summary>The duration in seconds; 0 until the file was read.</summary>
    public double Duration => _duration;

    /// <summary>Whether sound is going to a real device (false: a silent clock stands in, as when the machine has no audio device).</summary>
    public bool UsesDevice => _device switch
    {
        null => _deviceReleased,
        // A suspended stream no longer says whether it had a device, so the answer from before it was suspended stands.
        { State: DeviceState.Suspended } => _suspendedWithDevice,
        var device => device.State != DeviceState.NoDevice,
    };

    private bool _suspendedWithDevice;

    private void SuspendDevice()
    {
        if (_device is { State: not DeviceState.Suspended } device)
        {
            _suspendedWithDevice = device.State != DeviceState.NoDevice;
            device.Suspend();
        }
    }

    /// <summary>Whether the sound device is open right now, for tests.</summary>
    internal bool HoldsDevice => _device is not null;

    // A suspended output device keeps its service thread, which wakes a few times a second for as long as it is open: an element paused for a good
    // while gives the device back, and the next play opens it again (a few milliseconds), so a paused page costs nothing.
    private const int DeviceReleaseDelayMilliseconds = 2000;

    private Timer? _releaseTimer;
    private bool _deviceReleased;

    /// <summary>Set before the first play to use the silent clock whatever devices the machine has, for tests.</summary>
    internal bool SilentClockOnly { get; set; }

    /// <summary>Runs on a player thread just before it waits, so a test can dispose the player at exactly that point.</summary>
    internal volatile Action? BeforeWait;

    /// <summary>Runs on the silent clock's thread when it has found nothing playing and is about to sleep, so a test can start playback exactly there.</summary>
    internal volatile Action? BeforeClockSleep;

    // False once the player is disposed. Dispose cancels the token, before or during the wait, and an exception that leaves a thread ends the app.
    private bool WaitUnlessDisposed(ManualResetEventSlim signal)
    {
        BeforeWait?.Invoke();
        try
        {
            signal.Wait(_cts.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private void ScheduleDeviceRelease()
    {
        if (_device is null || _disposed)
        {
            return;
        }

        _releaseTimer ??= new Timer(_ => _post(ReleaseIdleDevice), null, Timeout.Infinite, Timeout.Infinite);
        _releaseTimer.Change(DeviceReleaseDelayMilliseconds, Timeout.Infinite);
    }

    // UI thread.
    private void ReleaseIdleDevice()
    {
        if (_disposed || _playing || _device is null)
        {
            return;
        }

        _deviceReleased = UsesDevice;
        _device.Dispose();
        _device = null;
    }

    /// <summary>Frames the output consumed since the last seek, for tests.</summary>
    public long PlayedFrames => Interlocked.Read(ref _playedFrames);

    private void OpenAsync(string path)
    {
        MediaInfo info;
        try
        {
            _reader = GpuDevices.WhileLoaderIsQuiet(() => MediaReader.Open(path));
            info = _reader.Info;
            if (info.Audio is null && info.Video is null)
            {
                Fail(MediaErrorCode.SrcNotSupported, "The file has no audio or video track.");
                return;
            }
        }
        catch (MediaUnsupportedException e)
        {
            Fail(MediaErrorCode.SrcNotSupported, e.Message);
            return;
        }
        catch (Exception e) when (e is MediaException or InvalidDataException)
        {
            // HTML: data that cannot be read as media at all is an unsupported source; a decode error comes only after the metadata.
            Fail(MediaErrorCode.SrcNotSupported, e.Message);
            return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Fail(MediaErrorCode.Network, e.Message);
            return;
        }

        // Dispose and the start of the decode threads cannot interleave: a reader disposed between the check and the threads' first read would be read
        // by native decoder code that has been torn down.
        lock (_lifecycle)
        {
            if (_disposed)
            {
                lock (_reader)
                {
                    _reader.Dispose();
                }

                return;
            }

            StartThreads(info);
        }

        var width = info.Video?.Width ?? 0;
        var height = info.Video?.Height ?? 0;
        _post(() =>
        {
            if (_disposed)
            {
                return;
            }

            _ready = true;
            _sink.Metadata(_duration, width, height);
            _sink.Ready(MediaReadyState.EnoughData);
            if (_pendingSeek >= 0)
            {
                var t = _pendingSeek;
                _pendingSeek = -1;
                Seek(t);
            }

            ShowDue();
            if (_wantPlay)
            {
                StartOutput();
            }
        });
    }

    private void StartThreads(MediaInfo info)
    {
        // A file with pictures only is timed by a stream of silence the output (or the silent clock) consumes, so the clock works the same way.
        _silenceOnly = info.Audio is null;
        _rate = info.Audio?.SampleRate ?? 48000;
        _channels = Math.Clamp(info.Audio?.Channels ?? 2, 1, 2);
        _duration = info.Duration?.TotalSeconds ?? 0;
        // The decoder waits for 16384 free frames: at low sampling rates two seconds is less than that, so the ring is larger there.
        _ring = new float[(_rate < 11025 ? 32768 : _rate * RingSeconds) * _channels];
        _decodeThread = new Thread(DecodeLoop) { IsBackground = true, Name = "oneapp-audio-decode" };
        _decodeThread.Start();
        StartVideo(info);
    }

    private void Fail(MediaErrorCode code, string message) =>
        _post(() =>
        {
            if (!_disposed)
            {
                _sink.Failed(code, message);
            }
        });

    // ---- decoding ----

    private void DecodeLoop()
    {
        var reader = _reader!;
        var carry = new float[_channels];
        var haveCarry = false;
        var decoded = false;
        double phase = 0;
        long generated = 0;
        var epoch = Interlocked.Read(ref _epoch);
        while (!_disposed)
        {
            if (epoch != Interlocked.Read(ref _epoch))
            {
                epoch = Interlocked.Read(ref _epoch);
                generated = 0;
                phase = 0;
                haveCarry = false;
            }

            long free;
            lock (_gate)
            {
                free = _ring.Length - (_writeAt - _readAt);
            }

            if (_eof || free < 16384L * _channels)
            {
                _space.Reset();
                if (!WaitUnlessDisposed(_space))
                {
                    return;
                }

                continue;
            }

            if (_silenceOnly)
            {
                if (_duration > 0 && _baseSeconds + (generated * _speed / _rate) >= _duration)
                {
                    _eof = true;
                    continue;
                }

                const int silentFrames = 4800;
                generated += silentFrames;
                Push(new float[silentFrames * _channels], epoch);
                continue;
            }

            AudioBlock? block;
            bool got;
            try
            {
                lock (reader)
                {
                    if (epoch != Interlocked.Read(ref _epoch))
                    {
                        continue;
                    }

                    got = reader.TryReadAudio(out block);
                }
            }
            catch (Exception e) when (e is MediaException || e is ObjectDisposedException || e is InvalidOperationException)
            {
                // Damage after some sound, such as a file cut off: what came before plays and the media ends.
                if (!_disposed && decoded && e is MediaException)
                {
                    _eof = true;
                    continue;
                }

                if (!_disposed)
                {
                    Fail(MediaErrorCode.Decode, e.Message);
                }

                return;
            }

            if (!got || block is null)
            {
                _eof = true;
                continue;
            }

            decoded = true;
            using (block)
            {
                var inCh = block.Channels;
                var frames = block.Frames;
                var src = block.Samples.Span;
                var mixed = new float[frames * _channels];
                for (var i = 0; i < frames; i++)
                {
                    for (var c = 0; c < _channels; c++)
                    {
                        mixed[(i * _channels) + c] = src[(i * inCh) + c];
                    }
                }

                WriteResampled(mixed, frames, carry, ref haveCarry, ref phase, epoch);
            }
        }
    }

    // Linear interpolation at the playback rate; at 1 the frames pass unchanged.
    private void WriteResampled(float[] block, int frames, float[] carry, ref bool haveCarry, ref double phase, long epoch)
    {
        var ch = _channels;
        var speed = _speed;
        if (speed == 1)
        {
            Push(block.AsSpan(0, frames * ch), epoch);
            return;
        }

        var outFrames = new List<float>((int)(frames / speed * ch) + ch);
        var pos = phase;
        // Position -1 is the carried last frame of the previous block.
        while (true)
        {
            var i = (int)Math.Floor(pos);
            if (i + 1 >= frames)
            {
                break;
            }

            var f = (float)(pos - i);
            for (var c = 0; c < ch; c++)
            {
                var a = i < 0 ? (haveCarry ? carry[c] : block[c]) : block[(i * ch) + c];
                var b = block[((i + 1) * ch) + c];
                outFrames.Add(a + ((b - a) * f));
            }

            pos += speed;
        }

        phase = pos - frames;
        for (var c = 0; c < ch; c++)
        {
            carry[c] = block[((frames - 1) * ch) + c];
        }

        haveCarry = true;
        Push(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(outFrames), epoch);
    }

    private void Push(ReadOnlySpan<float> samples, long epoch)
    {
        lock (_gate)
        {
            if (epoch != Interlocked.Read(ref _epoch))
            {
                return;
            }

            for (var i = 0; i < samples.Length; i++)
            {
                _ring[(int)((_writeAt + i) % _ring.Length)] = samples[i];
            }

            _writeAt += samples.Length;
        }
    }

    // ---- output ----

    // Fills what the output asks for from the ring; the rest is silence. Called on the device's thread, or on the silent clock's.
    private void Render(Span<float> output)
    {
        var take = 0;
        lock (_gate)
        {
            _renders++;
            if (_playing)
            {
                var available = (int)Math.Min(output.Length, _writeAt - _readAt);
                available -= available % _channels;
                var gain = _muted ? 0f : _volume;
                for (var i = 0; i < available; i++)
                {
                    output[i] = _ring[(int)((_readAt + i) % _ring.Length)] * gain;
                }

                _readAt += available;
                take = available;
                _playedFrames += available / _channels;
            }
        }

        output[take..].Clear();
        _space.Set();
    }

    private void StartOutput()
    {
        if (!_ready || _disposed || _playing)
        {
            return;
        }

        _playing = true;
        _endedSent = false;
        _releaseTimer?.Change(Timeout.Infinite, Timeout.Infinite);
        _deviceReleased = false;
        if (_device is null && _silentThread is null)
        {
            try
            {
                if (!SilentClockOnly && !_silenceOnly && AudioDevices.IsAvailable)
                {
                    _device = AudioOutputDevice.Open((Span<float> block, in RenderContext _) => Render(block), new DeviceStreamOptions { SampleRate = _rate, Channels = _channels, LatencyMilliseconds = 40 });
                    _device.Start();
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // No usable device (no sound server, a refused format): the clock still runs, silently, so the element behaves the same.
                _device?.Dispose();
                _device = null;
            }

            if (_device is null)
            {
                _silentThread = new Thread(SilentLoop) { IsBackground = true, Name = "oneapp-audio-clock" };
                _silentThread.Start();
            }
        }
        else if (_device is not null)
        {
            _device.Resume();
        }

        _silentWake.Set();
        _space.Set();
        _ticker ??= new Timer(_ => _post(Tick), null, 100, 100);
        _ticker.Change(100, 100);
        VideoPlaying(true);
    }

    // A device that opened but never asks for sound (no sound server, an unplugged output) would freeze the clock: after half a second without progress
    // the silent clock takes over, so the element still plays through in time.
    private void CheckDevice()
    {
        if (_device is null)
        {
            return;
        }

        var played = Interlocked.Read(ref _playedFrames);
        bool buffered;
        lock (_gate)
        {
            buffered = _writeAt > _readAt;
        }

        if (played != _lastPlayed || !buffered)
        {
            _lastPlayed = played;
            _stalls = 0;
            return;
        }

        if (++_stalls >= 5)
        {
            _device.Dispose();
            _device = null;
            _silentThread = new Thread(SilentLoop) { IsBackground = true, Name = "oneapp-audio-clock" };
            _silentThread.Start();
            _silentWake.Set();
        }
    }

    private long _lastPlayed = -1;
    private int _stalls;

    private void SilentLoop()
    {
        var watch = Stopwatch.StartNew();
        var last = 0.0;
        var scratch = new float[_rate * _channels / 10 + _channels];
        while (!_disposed)
        {
            if (!_playing)
            {
                // Reset, then look again: a play that arrived between the two would otherwise have its wake-up erased, and the clock would sleep through it.
                _silentWake.Reset();
                if (_playing)
                {
                    continue;
                }

                BeforeClockSleep?.Invoke();
                if (!WaitUnlessDisposed(_silentWake))
                {
                    return;
                }

                last = watch.Elapsed.TotalSeconds;
                continue;
            }

            Thread.Sleep(10);
            var now = watch.Elapsed.TotalSeconds;
            var frames = (int)((now - last) * _rate);
            if (frames <= 0)
            {
                continue;
            }

            last += frames / (double)_rate;
            var span = scratch.AsSpan(0, Math.Min(scratch.Length, frames * _channels));
            Render(span);
        }
    }

    // How often the output asked for sound and the position was reported to the element, so a stall can be told apart: no sound asked for, or no report.
    private long _renders;
    private long _reports;

    /// <summary>Where the player and its threads stand, for the message of a test that waited for playback in vain.</summary>
    internal string Describe()
    {
        lock (_gate)
        {
            return $"ready={_ready} playing={_playing} eof={_eof} written={_writeAt} read={_readAt} played={_playedFrames} renders={_renders} reports={_reports} " +
                $"device={_device?.State.ToString() ?? "none"} deviceError={_device?.LastError} clock={_silentThread?.ThreadState} decode={_decodeThread?.ThreadState}";
        }
    }

    private void Tick()
    {
        if (_disposed || !_playing)
        {
            return;
        }

        _reports++;
        _sink.Time(Position);
        CheckDevice();
        bool drained;
        lock (_gate)
        {
            drained = _eof && _readAt >= _writeAt;
        }

        if (drained && !_endedSent)
        {
            _endedSent = true;
            _playing = false;
            _ticker?.Change(Timeout.Infinite, Timeout.Infinite);
            SuspendDevice();
            ScheduleDeviceRelease();
            VideoPlaying(false);
            _sink.Time(_duration > 0 ? _duration : Position);
            _sink.Ended();
        }
    }

    // ---- IMediaPlayer ----

    public void Play()
    {
        _wantPlay = true;
        StartOutput();
    }

    public void Pause()
    {
        _wantPlay = false;
        if (!_playing)
        {
            return;
        }

        _playing = false;
        _ticker?.Change(Timeout.Infinite, Timeout.Infinite);
        SuspendDevice();
        ScheduleDeviceRelease();
        VideoPlaying(false);
    }

    public void Seek(double seconds)
    {
        // A closed player may have left its reader locked by a decoder that never answered.
        if (_disposed)
        {
            return;
        }

        if (!_ready)
        {
            _pendingSeek = seconds;
            _post(() => { if (!_disposed) { _sink.Seeked(); } });
            return;
        }

        var target = Math.Max(0, _duration > 0 ? Math.Min(seconds, _duration) : seconds);

        lock (_gate)
        {
            Interlocked.Increment(ref _epoch);
            _readAt = _writeAt = 0;
            _playedFrames = 0;
            _baseSeconds = target;
            _eof = false;
        }

        VideoFlush();

        lock (_reader!)
        {
            try
            {
                _reader.Seek(TimeSpan.FromSeconds(target));
            }
            catch (Exception e) when (e is MediaException or InvalidOperationException or NotSupportedException)
            {
                Fail(MediaErrorCode.Decode, e.Message);
                return;
            }
        }

        _space.Set();
        VideoSought();
        _endedSent = false;
        _post(() =>
        {
            if (!_disposed)
            {
                _sink.Seeked();
                _sink.Time(Position);
            }
        });
    }

    public void SetVolume(double volume)
    {
        lock (_gate)
        {
            _volume = (float)Math.Clamp(volume, 0, 1);
        }
    }

    public void SetMuted(bool muted)
    {
        lock (_gate)
        {
            _muted = muted;
        }
    }

    public void SetPlaybackRate(double rate)
    {
        if (!(rate > 0) || rate == _speed)
        {
            return;
        }

        // What is in the ring was made at the old rate: start again from the position at the new one.
        var at = Position;
        lock (_gate)
        {
            _speed = rate;
        }

        if (_ready)
        {
            Seek(at);
        }
        else
        {
            _speed = rate;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        lock (_lifecycle)
        {
            _disposed = true;
        }

        _playing = false;
        _cts.Cancel();
        _space.Set();
        _silentWake.Set();
        _ticker?.Dispose();
        _releaseTimer?.Dispose();
        _videoTimer?.Dispose();
        _videoSpace.Set();
        _device?.Dispose();
        _decodeThread?.Join(500);
        _videoThread?.Join(500);
        // A system decoder can stay inside a read for good. Its reader is then left open: closing a window must not wait for it.
        if (_reader is { } r && Monitor.TryEnter(r, 500))
        {
            try
            {
                r.Dispose();
            }
            finally
            {
                Monitor.Exit(r);
            }
        }

        if (_temporary is not null)
        {
            try
            {
                File.Delete(_temporary);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The temporary copy of a data: address; the system's temp folder takes it eventually.
            }
        }
    }
}
