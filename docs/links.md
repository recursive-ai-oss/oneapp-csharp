# Links, shortcuts and access keys

A native window follows `<a href>` the way a browser does, takes keys with nothing focused, and runs `accesskey`. On the browser path
(`OneApp.Browser`) the browser does all of this itself; nothing here applies there.

## Following links

A click on an `<a href>` or `<area href>`, or Enter on a focused one, that no listener cancelled (`preventDefault`) follows the link after the click has
finished dispatching (HTML Living Standard, following hyperlinks). First the app hears about it, then the default runs.

| The `href` is | `LinkActivation.Kind` | Default |
|---|---|---|
| an absolute `http`, `https`, `mailto` or `tel` address, or a relative one that the page's base address (`AppOptions.BaseUrl`, `<base href>`) turns into one | `External` | `AppHost.OpenUrl`: the system's handler |
| `#id`, `#name`, `#top`, `#` (or the page's own address with a fragment) | `Fragment` | scroll to the fragment |
| anything else: a relative address with no base, `file:`, a scheme only the app knows | `Other` | nothing |

```csharp
host.LinkActivated += link =>
{
    if (link.Kind == LinkKind.Other)          // an in-app route such as href="settings/profile"
    {
        router.Go(link.Href);
        link.Handled = true;                   // skip the default
    }
};
```

Handlers on the window (`AppWindow.LinkActivated`) run first, then those on the host (`AppHost.LinkActivated`); all of them run, and each can read
`Handled` as the earlier ones left it. `Handled = true` skips the default action, for every kind. `AppOptions.OpenLinks = false` turns opening
external addresses off, for an app that handles them all itself; fragments still scroll unless handled. `target="_blank"` makes no difference: an
app window has no tabs, so the default for an external address is the same.

If opening fails (no portal on Linux, nothing registered for the scheme) the failure goes to `AppHost.LinkOpenFailed(url, exception)` and is otherwise
dropped. `AppHost.OpenUrl(url)` and `AppWindow.OpenUrl(url)` open an address directly and throw instead: `ArgumentException` for anything but an
absolute `http`, `https`, `mailto`, `tel` or local `file` address (a `file` address is opened like `AppShell.OpenPathAsync`, so a missing file throws `FileNotFoundException` and a later failure goes to `LinkOpenFailed`; with `AppOptions.UrlOpener` set, that opener gets only the four web and phone schemes, and a page's link never opens a `file` address), `MobileCapabilityException` where the backend has no handler, `ShellUnavailableException` where
a desktop's portal or program is missing or silent. Call them on the UI thread.

`AppOptions.UrlOpener` replaces the system's handler, to show addresses in the app's own window or to record them in a test. A headless app on the
stand-ins (`AppOptions.DesktopServices`) records addresses without opening anything, and the harness verb `opened_urls` lists them (`{"urls": [...]}`,
oldest first; `clear` empties the list), so a test can click a link and read what was opened:

```
oneapp click '#web'
oneapp call opened_urls '{}'        # {"urls":["https://example.com/docs"]}
```

## Visited links

`a:visited` rules paint once the app opts in with `AppOptions.TrackVisitedLinks = true`. The window then adds every link it follows (whether or not a `LinkActivated` handler took it) to `AppHost.VisitedLinks`, shared by all windows, and the page restyles. The app can fill it (`Add`, for instance from a saved list in `Addresses`), query it (`Contains`) and `Clear` it. It lives in memory only.

Privacy limits, as browsers apply them: only colour properties of `:visited` rules take effect, and `getComputedStyle`, selectors and layout answer as if no link were visited, so a page cannot read the history. Addresses are compared whole (fragment included) after resolving against the page's base address; a page with no base address has no absolute address for a relative link, so it is never recorded. The history is off unless the app asks for it, and the app decides whether to save it. Not used in a browser, which keeps its own.

## Fragments

`#id` scrolls the element with that `id` (or, failing that, an `<a name>`) to the top of every scroll container above it, innermost first, and
the document. The browser rules apply: the id is percent-decoded and matched exactly; `#` and `#top` scroll to the top unless an element has that
id; an unknown fragment does nothing. A target that can take focus (a field, a link, `tabindex`) is focused. The engine does not yet let a host
set the sequential focus navigation starting point, so after a jump to a plain heading Tab starts from the last place clicked rather than from the
heading.

## Keys with nothing focused

A key event with nothing focused goes to the document's `<body>` (UI Events). Because no component template can put a handler on the body,
OneApp also delivers it to the `on:keydown`, `on:keyup` and `on:keypress` handlers of the component tree's **root elements** (the elements the
top-level component puts in the body), so a handler on the outermost element sees app-wide keys, and sees keys from focused controls too, which
bubble up to it. `PreventDefault` and `StopPropagation` work as usual.

```html
<div on:keydown="OnKey"> ... </div>
```
```csharp
private void OnKey(KeyboardEvent e)
{
    if (e.Key == "k" && (e.Modifiers & EventModifiers.Control) != 0) { Palette = !Palette; e.PreventDefault(); }
}
```

For shortcuts written in C#, a window has two hooks that receive `WindowKey` (`Key`, `Code`, `PhysicalKey`, `IsDown`, `Modifiers`, `Handled`):

- `AppWindow.PreviewKey` sees every key press and release **before** the page. `Handled = true` keeps it from the page entirely, and a character it would
  have typed is not typed. Use it for shortcuts that must beat the focused control.
- `AppWindow.KeyUnhandled` sees every key the page did **not** cancel, whatever has focus, including nothing. Use it for Ctrl+K, Ctrl+W and the like.
  `Handled = true` also stops access keys from running for that key.

Both run on the UI thread, once for the press and once for the release. Held keys repeat the press.

## Access keys

`accesskey="s"` (a space-separated list of single characters, compared without regard to case) makes **Alt+S** on Windows and Linux, and
**Control+Option+S** on macOS, focus the element and, when it has an activation behavior (links, buttons, checkboxes, radios, summaries, labels),
click it. Shift may be added. Elements that are not rendered or are disabled are skipped; when several elements share a key, repeated presses move to
the next one after the focused element. The chord runs after the page saw the key, only when no listener cancelled `keydown` and `KeyUnhandled` did
not handle it, as in a browser.

## Sample and checks

`samples/Links` shows all of it: web, mail, tel, fragment and app-route links, a link into a scrolling box, access keys and an app-wide Ctrl+K.
Under the harness, `click` on a link, `press Ctrl+k` and `press Alt+s` drive it without a window system.
