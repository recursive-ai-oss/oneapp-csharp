# Audio and video

`<audio>` and `<video>` elements play in a window and in the browser with the same markup and the same C# API.

```html
<video ref="{Clip}" src="{Src}" controls on:timeupdate="Tick" on:ended="Done"></video>
```
```csharp
public ElementRef Clip { get; } = new();
private void Toggle() { var m = Clip.Media; if (m.Paused) m.Play(); else m.Pause(); }
```

`ElementRef.Media` (OneUI's `MediaElement`) has `Play`, `Pause`, `Load`, `CurrentTime`, `Duration`, `Paused`, `Ended`, `Volume`, `Muted`, `PlaybackRate`, `Loop`, `EnterFullscreen`, `ExitFullscreen` and `State`. The media events are bound with `on:` like any event (`loadedmetadata`, `canplay`, `play`, `pause`, `seeked`, `timeupdate`, `volumechange`, `ended`, `error`, ...) and carry a plain `DomEvent`; read the details from `State`. `samples/Media` and `samples/Media.Browser` are one component run both ways.

## Natively

| What | How |
|---|---|
| Sources | `file:` and `data:` addresses (a `data:` one is written to a temporary file the decoder reads). A network address ends in a `network` error for now. |
| Sound | OneMedia reads the container, OneAudio decodes, and the system output plays it. The playback position is what the output consumed, so the picture follows the sound. With no audio device a silent clock stands in (`soundDevice` is false in the harness verb). |
| Pictures | OnePlatform.Media decodes (Media Foundation, AVFoundation, Vulkan Video on Linux; see its docs for codecs). Each picture is given to the page as the element's image; only the video's box is repainted. Pictures that are late are dropped, not queued. A codec the system cannot decode ends in a `srcNotSupported` error and the poster stays. |
| Picture-only files | Timed by a stream of silence, so the clock works the same way. |
| Idle | Paused, nothing runs: no timers fire and no frames are drawn. |
| Fullscreen | The element's button or `requestFullscreen` makes the element's window fullscreen; the element is told when the window is. |

## In the browser

The real elements play. `ElementRef.Media` calls the element's own properties and methods through the bridge (a `play()` the browser refuses leaves the element paused, readable from `State`).

## Harness

`media` lists the page's media elements, or with a selector reads one and drives it (`play`, `seek`, `volume`, `muted`, `rate`, `loop`). See `harness.md`.
