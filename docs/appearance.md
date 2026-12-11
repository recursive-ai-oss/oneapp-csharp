# Following the system's appearance

A page answers the user-preference and interaction media features from the operating system's settings, restyles in place when they change, and is zoomed by the system's text size. The values come from `OnePlatform`'s `SystemAppearance` (Linux portal, Windows, macOS, Android, iOS and the browser; see its `docs/appearance.md`); the app reads them from `AppHost`.

| Setting | Page |
|---|---|
| Colour scheme (light, dark) | `prefers-color-scheme`; the page's `color-scheme` property, the default text and canvas colours, form controls and scrollbars follow it (CSS Color Adjust 1 section 2). |
| Reduced motion | `prefers-reduced-motion: reduce`. The engine does not switch transitions off by itself; the page's CSS says what to do (`@media (prefers-reduced-motion: reduce) { * { transition: none } }`). |
| Reduced transparency | `prefers-reduced-transparency: reduce`. |
| Contrast | `prefers-contrast: more`, `less` or `custom`. |
| Forced colours (high contrast) | `forced-colors: active`; the system's palette (or the standard light or dark forced palette when the platform gives none) becomes the system colours, and the engine applies forced-colours mode (CSS Color Adjust 1 section 3). The scheme follows the palette's canvas. |
| Accent colour | The `AccentColor` system colour (and a readable `AccentColorText`): `accent-color: auto` controls (checked boxes, ranges, progress) take it. |
| Pointer and hover | `pointer`, `any-pointer` (fine wins when the device has both), `hover`, `any-hover`. |
| Text scale | The page is laid out as a zoom of `scale × text scale`: lengths in the page grow with it, and media queries on width see the narrower viewport (at 2.0 a 1000-pixel window answers as a 500-pixel one, as a browser does at 200 % zoom). |

## In code

```csharp
using var host = AppHost.Create(new AppOptions(new Main()) { ColorScheme = ColorSchemePreference.System });

SystemAppearance system = host.SystemAppearance;           // what the OS says
host.AppearanceChanged += a => theme.Dark = a.ColorScheme == ColorScheme.Dark;
host.ColorScheme = ColorSchemePreference.Dark;             // the app's own setting: System, Light or Dark
host.MainWindow.ColorScheme = ColorSchemePreference.Light; // one window's own choice, over the app's
```

- `AppHost.SystemAppearance`: the OS's values. `AppHost.AppearanceChanged` is raised on the UI thread after the OS changed and the windows have followed.
- `AppHost.ColorScheme` / `AppOptions.ColorScheme` / `AppWindowOptions.ColorScheme`: **System** (default) follows the OS; **Light** or **Dark** fixes the scheme for the app or window. A window's choice wins over the app's.
- `AppWindow.Appearance`: what the window shows (the OS's values with the app's and window's scheme and the text scale it follows). `AppWindow.TextZoom` is the zoom factor.
- `AppOptions.FollowTextScale` (default true) and `AppWindow.FollowTextScale` opt out of the text scale for an app that has its own size setting.

A change restyles the page in place: the page object, focus, caret, scroll positions, typed values and running `matchMedia` watches stay, and watches fire when their answer flips. A page without `color-scheme: light dark` keeps its light colours under a dark system (CSS Color Adjust 1 section 2); say it on `:root` or `body` to take the dark defaults.

## The kit

The kit's dark tokens are declared on `.theme.dark` (see `docs/kit.md`), applied by `<Theme Dark="{...}">`, not by a media query: an app that follows the system sets `Dark` from the system's scheme and updates it in `AppearanceChanged`, as `samples/Relay` does:

```csharp
relay.Dark = host.SystemAppearance.ColorScheme == ColorScheme.Dark;
host.AppearanceChanged += a => relay.Dark = a.ColorScheme == ColorScheme.Dark;
```

Pages that are not kit-based can write plain `@media (prefers-color-scheme: dark)` rules, or set `color-scheme: light dark` and take the browser's dark defaults.

## Testing: the `appearance` harness verb

`appearance` reads the OS's values, what the window shows and the media features the page answers with right now, and changes them through `OnePlatform`'s override, so nothing on the machine changes (`docs/harness.md`):

```
appearance {"colorScheme":"dark","reducedMotion":true,"textScale":1.5}
appearance {"appColorScheme":"light"}      # the app's own choice
appearance {"reset":true}                  # follow the system again
```

Other arguments: `reducedTransparency`, `forcedColors`, `contrast` (`none|more|less|custom`), `pointer` (`fine|coarse|none`; sets `pointer` and `any-pointer`), `hover` (sets `hover` and `any-hover`), `anyPointer` (`none|fine|coarse|both`) and `anyHover`, which are applied after those two and change only `any-pointer` and `any-hover` (a desktop with a touchscreen: `"pointer":"fine","anyPointer":"both"`), `windowColorScheme`. In `system`, a device set that has both kinds reads back as `both`; the page's `any-pointer` (in `media`) is `fine` then (fine wins when the device has both).

## In the browser

The browser answers the media queries itself, from the real OS and browser settings. `AppHost` is a native type, so a browser build has no `AppHost.ColorScheme`; an app there reads `matchMedia` through its own script or sets a `dark` class. The text scale is the browser's own text zoom.
