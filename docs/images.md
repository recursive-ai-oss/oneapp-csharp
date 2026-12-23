# Images

A page names a picture by address, as in a browser: `<img src="img/logo.png">`, `srcset`, `<picture>`, and `url(...)` in CSS (`background`, `list-style-image`, `border-image`, `mask`). OneApp resolves the address, loads the file and draws it. The same markup works unchanged in the browser path, where the browser does the loading.

## Where relative addresses start

A relative address resolves against the page's base address (HTML "document base URL"):

- the window's base address, `AppOptions.BaseUrl` or `AppWindowOptions.BaseUrl`, a `file:` address of a folder (an `https:` address makes relative pictures network pictures). The default is the **content root**: the folder of the running program, where publishing puts your assets. On Android it is the app's working folder, where the package's assets are unpacked at start;
- moved by a `<base href="...">` in the page's `<head>` when there is one (read when the page is made).

A `url(...)` in a linked style sheet resolves against that sheet's own address, so `url(../img/bg.png)` in `css/site.css` finds `img/bg.png`. In a component's own CSS, an inline `<style>` or a `style` attribute there is no sheet address and it resolves against the base address like `src` does.

## Where pictures come from

| Address | Loaded |
|---|---|
| relative | against the base address, then as below |
| `file:` | read from disk when the page first asks (limit 64 MiB) |
| `http:`, `https:` | fetched in the background (30 s timeout, limit 64 MiB, one try per address per app). The page lays out without the picture at first, then again when it arrives, as in a browser |
| `data:` | decoded in place |

A picture that is missing, unreadable, not an image or too big is a broken image: the box and the `alt` text lay out as in a browser, and the element gets an `error` event. Formats: PNG (animated PNG played, see below), JPEG, WebP, GIF and animated WebP (played), BMP, ICO and SVG. AVIF is not decoded. A picture registered by the app, or supplied by `AppOptions.ImageSource` (see [embedding](embedding.md)), under the address as written wins over loading.

Network pictures need a network. On Android, a release package declares no internet permission unless the project sets `OneAppAndroidInternet` to `true`.

## Shipping the files

List the files the pages name as `OneAppAsset` items. They are copied beside the program on build and publish, keeping their folders, and every package carries them: AppImage, deb, MSIX, DMG, an Android `.apk` or `.aab` (as package assets, unpacked into the working folder at start) and an iOS bundle. A browser project keeps its pictures in `wwwroot`, and the browser resolves them against the page.

```xml
<ItemGroup>
  <OneAppAsset Include="img/**" />
</ItemGroup>
```

`Link="name/inside/app.png"` on an item chooses the name inside the app's folder. Files the app reads by other means (a `Content` item with `CopyToPublishDirectory`) are copied the same way on desktop; only `OneAppAsset` files go into an Android package.

## `load` and `error`

An `img` gets `load` when its picture is there and `error` when it cannot be had, once per address it shows (HTML "update the image data"). Neither bubbles. In a component:

```html
<img src="{Photo}" alt="Ada" on:load="Shown" on:error="Missing" />
```

In an HTML page add the listener to the element (`page.Events.AddEventListener(EventTarget.Of(page.FindElement("photo")), "error", ...)`). While a network picture is still on its way nothing fires.

## `srcset`, `sizes` and `<picture>`

OneApp picks the picture as HTML describes: a `<picture>` source whose `media` matches and whose `type` is decodable, else the `img`'s own `srcset` and `sizes`, else `src`; the lowest density that is at least the window's scale, else the highest. A `2x` picture is shown at half its pixel size. Media conditions understand `width`, `height`, `orientation` and `resolution` (including `min-` and `max-` forms and range syntax); `sizes` lengths understand `px`, `em`, `rem`, `vw`, `vh`, `vmin`, `vmax`, `pt`, `cm`, `mm` and `in` (not `calc()`, which counts as `100vw`). The choice is made when the page is laid out, and again when the window's size or scale changes.

## Example

```csharp
using OneApp;

using var host = AppHost.Create(new AppOptions("""
    <body style="margin:0;font:14px sans-serif">
      <img src="img/logo.png" width="64" height="64" alt="Logo">
      <img src="https://example.org/photo.jpg" width="200" alt="Photo">
      <div style="width:120px;height:60px;background:url(img/pattern.png)"></div>
    </body>
    """) { Title = "Pictures" });
host.Run();
```

with `<OneAppAsset Include="img/**" />` in the project file and the pictures in `img/`.

## Limits

- Animated pictures inside `iframe`, `object` and `embed` documents show their first frame.
- A picture file that changes while the app runs is not reloaded.
- `loading="lazy"` loads immediately.

## Animated pictures

GIF, animated WebP and APNG play in the window: each frame shows for its own delay (20 ms or less becomes 100 ms, as in browsers), the loop count in the file is honored (none in a GIF plays once; 0 plays for ever) and a finished picture rests on its last frame. The app's loop sleeps between frames: it wakes at the time the next frame is due and not at all when nothing animates, so a finished GIF costs no CPU. A picture scrolled out of view waits where it is and carries on from that frame. A hidden or minimized window (`AppWindow.IsVisible`, `IsMinimized`) holds every animation too. `prefers-reduced-motion` does not stop pictures, as in browsers.

Every frame has its own handle, and only the frames a window is showing are in the atlas; the others are decoded again when their turn comes, so memory does not grow with the number of loops. A file with more than 2048 frames shows its first frame. Two windows showing the same picture each have their own place in it. In the browser the page's own `img` element animates.
