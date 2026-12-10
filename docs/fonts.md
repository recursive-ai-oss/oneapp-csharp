# Fonts and emoji

A native window draws text with the fonts that ship with OneRender, the opt-in `RecursiveAI.OneRender.Fonts.*` packages the app references (Noto scripts, CJK, emoji), and any file in `AppOptions.Fonts`. A page names families with `font-family`; characters no named family has fall back to the packaged and added faces, so one page can mix scripts.

## Adding fonts

```csharp
var fonts = new[] { File.ReadAllBytes("fonts/Body-Regular.ttf") };
using var host = AppHost.Create(new AppOptions(html) { Fonts = fonts });
```

Each file is TrueType, OpenType/CFF or a collection's first face; its family name comes from the file. A file the font reader cannot load (damaged, or a font that has no outline table at all) does not stop the app: it is skipped, a line naming its index in `AppOptions.Fonts` and the reason goes to standard error, and `AppHost.SkippedFonts` lists the index. The page falls back to the faces that did load.

## Colour emoji

Reference `RecursiveAI.OneRender.Fonts.Emoji` and emoji draw in colour with no further code: the package registers Noto Color Emoji as the fallback for characters the page's own fonts lack. A colour glyph is a picture, so it keeps its own colours (the text `color` does not tint it), scales with the font size, and follows `opacity` like any other content. Emoji sequences that the font maps to one glyph (skin tones, flags, ZWJ families) are one glyph in layout and in drawing.

The GPU drawing and the CPU rasterizer (`capture --source raster`, PDF export) show the same picture at every display scale, in text, buttons, inputs and text areas; the caret and the selection are drawn around them as for any text.

What is supported today:

| Format | Where it is found | Drawn |
|---|---|---|
| `CBDT`/`CBLC` PNG bitmaps | Noto Color Emoji (the package's build) | yes |
| `COLR`/`CPAL`, `sbix`, `SVG ` | Segoe UI Emoji, Apple Color Emoji, newer Noto builds | not yet: the glyph shows as its plain outline, or not at all |

A text shadow of a colour glyph is not drawn.
