# Speech

`AppHost.SpeechSynthesis` is the Web Speech API's `speechSynthesis` for a native app: the same calls, events and error codes, spoken through the system's own text-to-speech service (Speech Dispatcher on Linux, SAPI on Windows, `AVSpeechSynthesizer` on macOS and iOS, `TextToSpeech` on Android). A page that runs in the browser keeps the browser's `speechSynthesis`; nothing here shadows it.

```csharp
var speech = host.SpeechSynthesis;
foreach (var v in speech.GetVoices()) Console.WriteLine($"{v.Name} {v.Lang} default={v.IsDefault} local={v.LocalService}");

var u = new SpeechSynthesisUtterance("Hello, world") { Lang = "en-US", Rate = 1.2 };
u.Start    += e => Console.WriteLine("start");
u.Boundary += e => Console.WriteLine($"word at {e.CharIndex}, {e.CharLength} long");
u.End      += e => Console.WriteLine($"end after {e.ElapsedTime:0.0} s");
u.Error    += e => Console.WriteLine("error " + SpeechSynthesisCodes.Name(e.Error!.Value));   // canceled, audio-hardware, ...
speech.Speak(u);        // queued behind earlier ones
speech.Cancel();        // the running one and the queue each raise Error(canceled)
```

| Web Speech | Here |
|---|---|
| `getVoices()`: `voiceURI`, `name`, `lang`, `default`, `localService` | `GetVoices()`: `VoiceUri`, `Name`, `Lang`, `IsDefault`, `LocalService` |
| `speak`, `cancel`, `pause`, `resume`; `speaking`, `pending`, `paused` | the same members, capitalised |
| `voiceschanged` | `VoicesChanged` (Android raises it when its engine is ready) |
| `SpeechSynthesisUtterance`: `text`, `lang`, `voice`, `rate` 0.1 to 10, `pitch` 0 to 2, `volume` 0 to 1 | the same; values outside are clamped |
| events `start`, `boundary` (`charIndex`, `charLength`, `name` = `word`), `pause`, `resume`, `end`, `error`, with `elapsedTime` | `Start`, `Boundary`, `Pause`, `Resume`, `End`, `Error` taking a `SpeechSynthesisEvent` |
| error codes `canceled`, `interrupted`, `audio-busy`, `audio-hardware`, `network`, `synthesis-unavailable`, `synthesis-failed`, `language-unavailable`, `voice-unavailable`, `text-too-long`, `invalid-argument`, `not-allowed` | `SpeechSynthesisErrorCode`; `SpeechSynthesisCodes.Name` gives the spelling |

- Everything is for the UI thread, and handlers run there, in the order the service reported the events and never inside the call that caused them. An utterance ends with `end` or with one `error`, never both. An utterance with no text starts and ends at once.
- No service is not an exception, as on the web: `GetVoices()` is empty and each utterance ends with `synthesis-unavailable`. `IsAvailable` and `UnavailableReason` say what to install or start (on Linux, a running Speech Dispatcher: see `SPEECHD_ADDRESS` in OnePlatform's speech notes).
- `Capabilities` reports what the system honours: word boundaries, pause, pitch and volume. Settings a system cannot honour are accepted and ignored. `Pause` keeps the queue paused until `Resume`, also for utterances queued meanwhile.
- `speaking` is true from the utterance's `start` until its end, paused or not; `pending` is true while one waits for its turn.

- On macOS and iOS the system raises the events while the app's Cocoa run loop runs, so an app on the headless backend gets no events there (the utterance stays pending); a window on the desktop does.

## Harness

The `speech` verb lists the voices and every utterance event since the host started (`trace`, each with seconds since its start, the word's `charIndex` and `charLength`, or the error), and can speak, `cancel`, `pause` and `resume`. `silent` speaks at volume 0, which macOS and Windows honour; for no sound at all on Linux point `SPEECHD_ADDRESS` at a private Speech Dispatcher whose output is ALSA's `null` device (OnePlatform's `tests/OnePlatform.SpeechProbe/speechd-probe.sh` starts one), and on a Windows machine with no sound device set `ONEPLATFORM_SPEECH_NULL_OUTPUT=1`.

```
oneapp call speech '{"speak":"Hello brave world","silent":true,"waitMs":5000}'
```
