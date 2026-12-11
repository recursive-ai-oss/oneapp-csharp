using System.Diagnostics;
using OnePlatform.Speech;

namespace OneApp;

/// <summary>
/// Why an utterance ended without being spoken to its end: the codes of the Web Speech API's <c>SpeechSynthesisErrorCode</c>. <see cref="SpeechSynthesisCodes.Name"/>
/// gives the specification's spelling (<c>audio-busy</c>).
/// </summary>
public enum SpeechSynthesisErrorCode
{
    /// <summary><see cref="SpeechSynthesis.Cancel"/> removed the utterance, after it started or while it waited.</summary>
    Canceled,

    /// <summary>Something spoke over it.</summary>
    Interrupted,

    /// <summary>The audio output is in use by something that will not share it.</summary>
    AudioBusy,

    /// <summary>The audio output is missing or failed.</summary>
    AudioHardware,

    /// <summary>The voice needs a network service that could not be reached.</summary>
    Network,

    /// <summary>No speech service can be reached, or it stopped.</summary>
    SynthesisUnavailable,

    /// <summary>The service failed on this text.</summary>
    SynthesisFailed,

    /// <summary>No voice speaks the language.</summary>
    LanguageUnavailable,

    /// <summary>The voice asked for is not installed.</summary>
    VoiceUnavailable,

    /// <summary>The text is longer than the service takes.</summary>
    TextTooLong,

    /// <summary>The service refused a setting.</summary>
    InvalidArgument,

    /// <summary>The system refused speech to this app.</summary>
    NotAllowed,
}

/// <summary>The specification's spellings of <see cref="SpeechSynthesisErrorCode"/>.</summary>
public static class SpeechSynthesisCodes
{
    /// <summary>The spelling the Web Speech API uses for a code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>For example <c>canceled</c> or <c>synthesis-unavailable</c>.</returns>
    public static string Name(SpeechSynthesisErrorCode code) => code switch
    {
        SpeechSynthesisErrorCode.Canceled => "canceled",
        SpeechSynthesisErrorCode.Interrupted => "interrupted",
        SpeechSynthesisErrorCode.AudioBusy => "audio-busy",
        SpeechSynthesisErrorCode.AudioHardware => "audio-hardware",
        SpeechSynthesisErrorCode.Network => "network",
        SpeechSynthesisErrorCode.SynthesisUnavailable => "synthesis-unavailable",
        SpeechSynthesisErrorCode.SynthesisFailed => "synthesis-failed",
        SpeechSynthesisErrorCode.LanguageUnavailable => "language-unavailable",
        SpeechSynthesisErrorCode.VoiceUnavailable => "voice-unavailable",
        SpeechSynthesisErrorCode.TextTooLong => "text-too-long",
        SpeechSynthesisErrorCode.InvalidArgument => "invalid-argument",
        _ => "not-allowed",
    };

    internal static SpeechSynthesisErrorCode From(SpeechError error) => error switch
    {
        SpeechError.Canceled => SpeechSynthesisErrorCode.Canceled,
        SpeechError.Interrupted => SpeechSynthesisErrorCode.Interrupted,
        SpeechError.AudioBusy => SpeechSynthesisErrorCode.AudioBusy,
        SpeechError.AudioHardware => SpeechSynthesisErrorCode.AudioHardware,
        SpeechError.Network => SpeechSynthesisErrorCode.Network,
        SpeechError.SynthesisUnavailable => SpeechSynthesisErrorCode.SynthesisUnavailable,
        SpeechError.SynthesisFailed => SpeechSynthesisErrorCode.SynthesisFailed,
        SpeechError.LanguageUnavailable => SpeechSynthesisErrorCode.LanguageUnavailable,
        SpeechError.VoiceUnavailable => SpeechSynthesisErrorCode.VoiceUnavailable,
        SpeechError.TextTooLong => SpeechSynthesisErrorCode.TextTooLong,
        SpeechError.InvalidArgument => SpeechSynthesisErrorCode.InvalidArgument,
        _ => SpeechSynthesisErrorCode.NotAllowed,
    };
}

/// <summary>One installed voice, with the members of the Web Speech API's <c>SpeechSynthesisVoice</c>.</summary>
/// <param name="VoiceUri">What the system calls the voice; stable while it is installed (<c>voiceURI</c>).</param>
/// <param name="Name">A name to show a person.</param>
/// <param name="Lang">The language as a BCP 47 tag such as <c>en-US</c>.</param>
/// <param name="IsDefault">True for the voice the system would use for the user's language (<c>default</c>).</param>
/// <param name="LocalService">True when the voice synthesises on this machine (<c>localService</c>).</param>
public sealed record SpeechSynthesisVoice(string VoiceUri, string Name, string Lang, bool IsDefault, bool LocalService);

/// <summary>What an utterance's event reports, as the Web Speech API's <c>SpeechSynthesisEvent</c> and <c>SpeechSynthesisErrorEvent</c>.</summary>
public sealed class SpeechSynthesisEvent
{
    internal SpeechSynthesisEvent(SpeechSynthesisUtterance utterance, string type, double elapsedTime, int charIndex = 0, int charLength = 0, string name = "",
        SpeechSynthesisErrorCode? error = null)
    {
        Utterance = utterance;
        Type = type;
        ElapsedTime = elapsedTime;
        CharIndex = charIndex;
        CharLength = charLength;
        Name = name;
        Error = error;
    }

    /// <summary>The utterance the event belongs to.</summary>
    public SpeechSynthesisUtterance Utterance { get; }

    /// <summary>The event type: <c>start</c>, <c>end</c>, <c>boundary</c>, <c>pause</c>, <c>resume</c> or <c>error</c>.</summary>
    public string Type { get; }

    /// <summary>Seconds since the utterance started (<c>elapsedTime</c>).</summary>
    public double ElapsedTime { get; }

    /// <summary>For <c>boundary</c>, the index in <see cref="SpeechSynthesisUtterance.Text"/>, in UTF-16 units, of the word's first unit (<c>charIndex</c>).</summary>
    public int CharIndex { get; }

    /// <summary>For <c>boundary</c>, the length of the word in units; 0 when the service does not say (<c>charLength</c>).</summary>
    public int CharLength { get; }

    /// <summary>For <c>boundary</c>, <c>word</c> (the only kind a system reports); otherwise empty (<c>name</c>).</summary>
    public string Name { get; }

    /// <summary>For <c>error</c>, why (<c>error</c>); otherwise null.</summary>
    public SpeechSynthesisErrorCode? Error { get; }
}

/// <summary>
/// A request to speak with the members of the Web Speech API's <c>SpeechSynthesisUtterance</c>. Set the handlers and settings, then give it to
/// <see cref="SpeechSynthesis.Speak"/>. Settings are read when it is spoken; a spoken utterance may be given again. Handlers run on the UI thread.
/// </summary>
public sealed class SpeechSynthesisUtterance
{
    private double _rate = 1;
    private double _pitch = 1;
    private double _volume = 1;

    /// <summary>Creates an utterance.</summary>
    /// <param name="text">What to say.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public SpeechSynthesisUtterance(string text = "")
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
    }

    /// <summary>What to say: plain text, not markup.</summary>
    public string Text { get; set; }

    /// <summary>The language as a BCP 47 tag, used to choose a voice when <see cref="Voice"/> is null. Empty: the user's language.</summary>
    public string Lang { get; set; } = "";

    /// <summary>The voice, one of <see cref="SpeechSynthesis.GetVoices"/>; null lets the system pick by <see cref="Lang"/>.</summary>
    public SpeechSynthesisVoice? Voice { get; set; }

    /// <summary>Speed as a multiple of the normal rate: 0.1 to 10, default 1. Values outside are clamped; NaN becomes 1.</summary>
    public double Rate
    {
        get => _rate;
        set => _rate = Clamp(value, 0.1, 10);
    }

    /// <summary>Pitch as a multiple of the voice's normal pitch: 0 to 2, default 1. Values outside are clamped; NaN becomes 1.</summary>
    public double Pitch
    {
        get => _pitch;
        set => _pitch = Clamp(value, 0, 2);
    }

    /// <summary>Loudness: 0 (silent) to 1 (full), default 1. Values outside are clamped; NaN becomes 1.</summary>
    public double Volume
    {
        get => _volume;
        set => _volume = Clamp(value, 0, 1);
    }

    /// <summary>The voice began to speak (<c>start</c>).</summary>
    public event Action<SpeechSynthesisEvent>? Start;

    /// <summary>The utterance was spoken to its end (<c>end</c>). Never raised together with <see cref="Error"/>.</summary>
    public event Action<SpeechSynthesisEvent>? End;

    /// <summary>The voice reached a word (<c>boundary</c>, with <see cref="SpeechSynthesisEvent.CharIndex"/> and <see cref="SpeechSynthesisEvent.CharLength"/>).</summary>
    public event Action<SpeechSynthesisEvent>? Boundary;

    /// <summary>Speech paused while this utterance was being spoken (<c>pause</c>).</summary>
    public event Action<SpeechSynthesisEvent>? Pause;

    /// <summary>Speech resumed (<c>resume</c>).</summary>
    public event Action<SpeechSynthesisEvent>? Resume;

    /// <summary>The utterance ended without being spoken to its end (<c>error</c>), including by <see cref="SpeechSynthesis.Cancel"/>.</summary>
    public event Action<SpeechSynthesisEvent>? Error;

    private static double Clamp(double value, double min, double max) => double.IsNaN(value) ? 1 : Math.Min(max, Math.Max(min, value));

    internal void Raise(SpeechSynthesisEvent e)
    {
        var handler = e.Type switch
        {
            "start" => Start,
            "end" => End,
            "boundary" => Boundary,
            "pause" => Pause,
            "resume" => Resume,
            _ => Error,
        };
        handler?.Invoke(e);
    }
}

/// <summary>
/// Speaking text aloud through the system's speech service, shaped like the Web Speech API's <c>speechSynthesis</c>: a queue of utterances, voices,
/// <see cref="Cancel"/>, <see cref="Pause"/> and <see cref="Resume"/>, and per-utterance events. Get it from <see cref="AppHost.SpeechSynthesis"/>.
/// A page running in a browser keeps the browser's own <c>speechSynthesis</c>; this is the native counterpart.
/// </summary>
/// <remarks>
/// All members are for the UI thread. Handlers run on it too, in the order the service reported the events. A system with no speech service is not an
/// error here, as on the web: <see cref="GetVoices"/> is empty and each utterance ends with <see cref="SpeechSynthesisErrorCode.SynthesisUnavailable"/>
/// (<see cref="UnavailableReason"/> says what to install or start).
/// </remarks>
public sealed class SpeechSynthesis : IDisposable
{
    private const int TraceLimit = 512;

    private readonly AppHost _host;
    private readonly List<Entry> _entries = [];
    private readonly List<SpeechTraceEntry> _trace = [];
    private SpeechSynthesizer? _synth;
    private string? _unavailable;
    private bool _tried;
    private bool _paused;
    private bool _disposed;
    private int _nextId = 1;
    private List<SpeechSynthesisVoice>? _voices;
    private int _voiceSource = -1;

    internal SpeechSynthesis(AppHost host) => _host = host;

    /// <summary>Raised when the list of voices changed (<c>voiceschanged</c>): a system whose engine starts late reports its voices this way.</summary>
    public event Action? VoicesChanged;

    /// <summary>True while an utterance is being spoken, even when paused (<c>speaking</c>).</summary>
    public bool Speaking => _entries.Any(e => e.Started);

    /// <summary>True while an utterance waits for its turn (<c>pending</c>).</summary>
    public bool Pending => _entries.Any(e => !e.Started);

    /// <summary>True between <see cref="Pause"/> and <see cref="Resume"/> (<c>paused</c>).</summary>
    public bool Paused => _paused;

    /// <summary>Whether this system has a speech service the app can reach; false until the first use finds out.</summary>
    public bool IsAvailable => Service() is not null;

    /// <summary>What is missing when <see cref="IsAvailable"/> is false (what to install or start); null otherwise.</summary>
    public string? UnavailableReason
    {
        get
        {
            _ = Service();
            return _unavailable;
        }
    }

    /// <summary>What the service reports it can do, or null when there is none.</summary>
    public SpeechCapabilities? Capabilities => Service()?.Capabilities;

    /// <summary>The installed voices (<c>getVoices</c>), empty without a service or while the system's engine is still starting.</summary>
    /// <returns>A snapshot; the voices are equal records, so a voice from an earlier call still names the same voice.</returns>
    public IReadOnlyList<SpeechSynthesisVoice> GetVoices()
    {
        var service = Service();
        if (service is null)
        {
            return [];
        }

        var source = service.Voices;
        if (_voices is null || _voiceSource != source.Count)
        {
            _voices = [.. source.Select(v => new SpeechSynthesisVoice(v.Id, v.Name, v.Language, v.IsDefault, v.IsLocal))];
            _voiceSource = source.Count;
        }

        return _voices;
    }

    /// <summary>Queues an utterance behind the ones already waiting (<c>speak</c>).</summary>
    /// <param name="utterance">What to say, with its handlers set.</param>
    /// <exception cref="ArgumentNullException"><paramref name="utterance"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">The host was disposed.</exception>
    public void Speak(SpeechSynthesisUtterance utterance)
    {
        ArgumentNullException.ThrowIfNull(utterance);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var entry = new Entry(_nextId++, utterance);
        var service = Service();
        if (service is null)
        {
            Fail(entry, SpeechSynthesisErrorCode.SynthesisUnavailable);
            return;
        }

        if (utterance.Text.Length == 0)
        {
            // Nothing to say: it starts and ends at once, as on the web.
            _entries.Add(entry);
            _host.Post(() =>
            {
                Emit(entry, "start");
                Complete(entry, null);
            });
            return;
        }

        SpeechVoice? voice = null;
        if (utterance.Voice is { } wanted)
        {
            voice = service.Voices.FirstOrDefault(v => v.Id == wanted.VoiceUri);
            if (voice is null)
            {
                Fail(entry, SpeechSynthesisErrorCode.VoiceUnavailable);
                return;
            }
        }

        SpeechUtterance request;
        try
        {
            request = new SpeechUtterance(utterance.Text)
            {
                Language = utterance.Lang.Length == 0 ? null : utterance.Lang,
                Voice = voice,
                Rate = utterance.Rate,
                Pitch = utterance.Pitch,
                Volume = utterance.Volume,
            };
        }
        catch (ArgumentException)
        {
            Fail(entry, SpeechSynthesisErrorCode.TextTooLong);
            return;
        }

        // The service raises these on its own threads; each goes through the host's queue, which keeps their order.
        request.Started += () => _host.Post(() => OnStarted(entry));
        request.Boundary += b => _host.Post(() => Emit(entry, "boundary", b.CharIndex, b.CharLength, "word"));
        request.Paused += () => _host.Post(() => Emit(entry, "pause"));
        request.Resumed += () => _host.Post(() => Emit(entry, "resume"));
        request.Finished += error => _host.Post(() => Complete(entry, error == SpeechError.None ? null : SpeechSynthesisCodes.From(error)));
        _entries.Add(entry);
        try
        {
            service.Speak(request);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or ObjectDisposedException)
        {
            _entries.Remove(entry);
            Fail(entry, SpeechSynthesisErrorCode.SynthesisFailed);
            return;
        }

        if (_paused)
        {
            // The service holds one paused state for everything it has; keep it for the new utterance.
            Guard(service.Pause);
        }
    }

    /// <summary>Stops the utterance being spoken and drops the queue; each ends with an <c>error</c> of <see cref="SpeechSynthesisErrorCode.Canceled"/> (<c>cancel</c>).</summary>
    public void Cancel()
    {
        if (_synth is { } service)
        {
            Guard(service.Cancel);
        }
    }

    /// <summary>Pauses the utterance being spoken, and keeps the queue paused until <see cref="Resume"/> (<c>pause</c>). A system that cannot pause ignores it (see <see cref="Capabilities"/>).</summary>
    public void Pause()
    {
        _paused = true;
        if (_synth is { } service)
        {
            Guard(service.Pause);
        }
    }

    /// <summary>Resumes after <see cref="Pause"/> (<c>resume</c>).</summary>
    public void Resume()
    {
        _paused = false;
        if (_synth is { } service)
        {
            Guard(service.Resume);
        }
    }

    /// <summary>Cancels what is queued and lets go of the speech service. Called when the host is disposed.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _synth?.Dispose();
        _synth = null;
    }

    /// <summary>Events of the utterances since the start, oldest first, at most 512; for the harness.</summary>
    internal IReadOnlyList<SpeechTraceEntry> Trace => _trace;

    private SpeechSynthesizer? Service()
    {
        if (_tried || _disposed)
        {
            return _synth;
        }

        _tried = true;
        try
        {
            _synth = SpeechSynthesizer.Create();
            _synth.VoicesChanged += () => _host.Post(() =>
            {
                _voices = null;
                VoicesChanged?.Invoke();
            });
        }
        catch (OnePlatform.Shell.ShellUnavailableException e)
        {
            _unavailable = e.Requirement;
        }
        catch (PlatformNotSupportedException e)
        {
            _unavailable = e.Message;
        }

        return _synth;
    }

    // A request the service cannot take fails like one it could not speak: an error event, after the caller's own code has finished.
    private void Fail(Entry entry, SpeechSynthesisErrorCode code)
    {
        _entries.Add(entry);
        _host.Post(() => Complete(entry, code));
    }

    // An utterance ends with its end or error event. One that finishes ahead of an earlier one (a cancel reports the waiting ones first) waits for
    // the earlier one's event, so the events come in the order the utterances were spoken.
    private void Complete(Entry entry, SpeechSynthesisErrorCode? error)
    {
        entry.Outcome = (error, true);
        while (_entries.FirstOrDefault(e => e.Outcome.Set && !_entries.Any(o => o.Id < e.Id && o != e)) is { } ready)
        {
            Finish(ready);
            if (ready.Outcome.Error is { } code)
            {
                Emit(ready, "error", error: code);
            }
            else
            {
                Emit(ready, "end");
            }
        }
    }

    private void OnStarted(Entry entry)
    {
        if (entry.Done || entry.Started)
        {
            return;
        }

        entry.Started = true;
        entry.Clock = Stopwatch.StartNew();
        Emit(entry, "start");
    }

    private void Finish(Entry entry)
    {
        entry.Done = true;
        _entries.Remove(entry);
    }

    private void Emit(Entry entry, string type, int index = 0, int length = 0, string name = "", SpeechSynthesisErrorCode? error = null)
    {
        var elapsed = entry.Clock?.Elapsed.TotalSeconds ?? 0;
        if (_trace.Count == TraceLimit)
        {
            _trace.RemoveAt(0);
        }

        _trace.Add(new SpeechTraceEntry(entry.Id, type, elapsed, index, length, error is { } code ? SpeechSynthesisCodes.Name(code) : null));
        entry.Utterance.Raise(new SpeechSynthesisEvent(entry.Utterance, type, elapsed, index, length, name, error));
    }

    private static void Guard(Action call)
    {
        try
        {
            call();
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            // The service went away: its pending utterances finish with their own error.
        }
    }

    private sealed class Entry(int id, SpeechSynthesisUtterance utterance)
    {
        public int Id { get; } = id;

        public SpeechSynthesisUtterance Utterance { get; } = utterance;

        public bool Started { get; set; }

        public bool Done { get; set; }

        public Stopwatch? Clock { get; set; }

        // Set when the service or the host has ended it; the event waits until no earlier utterance is left.
        public (SpeechSynthesisErrorCode? Error, bool Set) Outcome { get; set; }
    }
}

/// <summary>One utterance event as the harness lists it.</summary>
internal readonly record struct SpeechTraceEntry(int Utterance, string Type, double ElapsedSeconds, int CharIndex, int CharLength, string? Error);
