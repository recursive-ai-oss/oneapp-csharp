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
| Picture in picture | The overflow menu of a video's controls offers *Picture in picture* where the window system can keep a window above the others (`AppWindow.CanKeepAbove`); where it cannot, the entry is absent. `AppWindow.RequestPictureInPicture(id)` does the same from code (the Picture-in-Picture specification's `requestPictureInPicture()`) and throws `PictureInPictureUnavailableException`, with the reason, where it is not available; `AppHost.ExitPictureInPicture()` closes the small window. The small window (320 px wide, decorated, resizable, kept above the others) shows the pictures of the element's own player: there is one decoder, and the element keeps playing, pausing and seeking as before. A click on the small window plays or pauses the element; closing the window leaves playback with the element. The element receives `enterpictureinpicture` and `leavepictureinpicture` (bubbling). One video floats at a time; a second request replaces the first. `AppWindow.PictureInPictureElementId` and `AppHost.PictureInPictureWindow` say what floats. Under KWin on Wayland keep-above is applied to every window of the app together (see `window.md`), so the app's other windows are kept above while the small window is open. |

## From components

`ElementRef.Media` reaches the members OneUI's `MediaElement` has, in a native window and in the browser:

| Member | Natively | In the browser |
|---|---|---|
| `RequestPictureInPicture()`, `ExitPictureInPicture()`, `PictureInPicture` | The same small window as `AppWindow.RequestPictureInPicture`. The request returns false (the specification's rejection) for an audio element, a video whose metadata has not loaded (`readyState` 0), a disabled one, or a system that cannot keep a window above the others. `enterpictureinpicture` and `leavepictureinpicture` reach the element's handlers, also when the person closes the small window or a second request replaces the first. | The element's `requestPictureInPicture()`. The browser decides later whether it floats (user activation, support), so read `PictureInPicture` or listen for `enterpictureinpicture`; false comes back at once only when the API is missing or the element is disabled. |
| `DisablePictureInPicture` | Stored; setting it while the element floats brings it back. | The element's property. |
| `DefaultPlaybackRate`, `PreservesPitch` | Stored and read back; changing the default rate raises `ratechange`. The players change the rate by resampling, so `PreservesPitch` is reported but pitch is not kept yet. | The element's properties. |
| `FastSeek(seconds)` | A seek (reading from a file makes every position as cheap as another). | `fastSeek` where it exists, otherwise `currentTime`. |
| `NetworkState`, `CurrentSrc`, `Buffered` | The engine's element. | The element's. |
| `Seekable`, `Played` | `Seekable` is the whole duration once it is known; `Played` runs from the start to the position (exact until the person seeks). | The element's ranges. |
| `CanPlayType(type)` | Answered from the system's decoders (`probably`, `maybe` or empty) through the engine's element; no decoder, no answer. | The browser's. |

## In the browser

The real elements play. `ElementRef.Media` calls the element's own properties and methods through the bridge (a `play()` the browser refuses leaves the element paused, readable from `State`).

## Harness

`media` lists the page's media elements, or with a selector reads one and drives it (`play`, `seek`, `volume`, `muted`, `rate`, `loop`). See `harness.md`.
