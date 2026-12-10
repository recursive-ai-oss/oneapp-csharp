# Fonts and emoji

A page's text is drawn with fonts from four places, searched in this order for each character:

1. **The families the CSS lists**, in order (`font-family: "Inter", "Noto Sans CJK JP", sans-serif`). For each name: fonts the app added (`AppOptions.Fonts`) and `@font-face` rules first, then the fonts packaged with OneRender (Liberation Sans, Serif and Mono, Carlito, Caladea, and the common names that stand for them: Arial, Helvetica, Times New Roman, Courier New, Calibri, Cambria), then **the fonts installed on the system** by that family name.
2. **The generic families.** `sans-serif`, `serif` and `monospace` are the packaged fonts on every machine, so text lays out the same everywhere. `system-ui`, `ui-sans-serif`, `ui-serif`, `ui-monospace`, `emoji`, `math` and `fangsong` are the installed fonts the platform uses for them, when there is one (table below); on a system that has none of them they are the packaged fonts, as before.
3. **The packaged fallback faces** (arrows, stars, key symbols) and the opt-in `RecursiveAI.OneRender.Fonts.*` packages the app references.
4. **System fallback**, for a character none of the above has: an installed font that has it, chosen by script and, for Han, by language (below). When no installed font has it either, the character draws as an empty box, as it always did.

A font file is read only when text first uses it. Starting the app reads each installed font's names and coverage flags, not the fonts: about 10 ms and 4 MB on a machine with 800 installed faces. A CJK collection is tens of megabytes and is read, once, the first time text needs a face from it.

## Where installed fonts are found

| Platform | Searched |
|---|---|
| Linux | The `<dir>` entries of fontconfig's `fonts.conf` and the files it includes (read as data, nothing is run), the `fonts` folder of each XDG data directory, `~/.fonts` |
| Windows | `%WINDIR%\Fonts` and `%LOCALAPPDATA%\Microsoft\Windows\Fonts` |
| macOS | `/System/Library/Fonts` (and its `Supplemental`, `Core`, `CoreAddition`, `LanguageSupport` folders), downloaded font assets, `/Library/Fonts`, `~/Library/Fonts` |
| Android | `/system/fonts` and the other font partitions; the fallback order and languages in `fonts.xml` |
| iOS | The system font folders the app may read |

TrueType and OpenType files, including collections (`.ttc`, `.otc`), are indexed. A family is found under its typographic name (`Noto Sans CJK JP`) and its legacy name; a face of a collection is picked by name like any other.

## System fallback by script and language

The script comes from the character's Unicode block. For Han the language comes from the nearest `lang` attribute (`ja`, `ko`, `zh-Hans`, `zh-CN`, `zh-Hant`, `zh-TW`, `zh-HK`); with none, from the user's UI language (`zh-Hans` if that is not Japanese, Korean or Chinese). Kana always takes the Japanese forms and Hangul the Korean ones. Then the installed families for that script are tried in order, the running platform's own first:

| Script | Windows | macOS | Linux and others |
|---|---|---|---|
| Han, `ja` | Yu Gothic UI, Yu Gothic, Meiryo | Hiragino Sans | Noto Sans CJK JP, IPAexGothic, … |
| Han, `ko` | Malgun Gothic | Apple SD Gothic Neo | Noto Sans CJK KR, NanumGothic, … |
| Han, `zh-Hans` | Microsoft YaHei | PingFang SC | Noto Sans CJK SC, WenQuanYi, Droid Sans Fallback, … |
| Han, `zh-Hant` / `zh-HK` | Microsoft JhengHei | PingFang TC / HK | Noto Sans CJK TC / HK, … |
| Arabic, Hebrew | Segoe UI, Tahoma | Geeza Pro, Arial Hebrew | Noto Sans Arabic / Hebrew, DejaVu Sans |
| Devanagari, Bengali, Tamil and the other Indic scripts | Nirmala UI | Kohinoor, Sangam MN | Noto Sans *Script*, Lohit |
| Thai, Lao, Khmer, Myanmar | Leelawadee UI | Thonburi, Sangam MN | Noto Sans *Script* |
| Georgian, Armenian, Ethiopic, Tibetan | Sylfaen, Nyala | Mshtakan, Kefa | Noto Sans *Script* |
| Symbols, math | Segoe UI Symbol, Cambria Math | Apple Symbols, STIX | Noto Sans Symbols, DejaVu Sans, STIX |
| Emoji | Segoe UI Emoji | Apple Color Emoji | Noto Color Emoji |

If none of those is installed, the installed font with the best coverage claim for the character's Unicode block (its OS/2 range bits, confirmed in its character map) is used, preferring regular upright faces. On Android the order and languages of `fonts.xml` come first. The fallback face is the family's regular weight; bold text in a fallback script is not synthesized.

`system-ui` is the interface font the desktop chose where it can be read (KDE's `kdeglobals`, GTK's `settings.ini`), else Segoe UI Variable / Segoe UI, SF or Helvetica Neue, Roboto, or Cantarell, Noto Sans, Ubuntu. `ui-monospace` is the desktop's fixed font, else Cascadia Mono / Consolas, SF Mono / Menlo, Noto Sans Mono / DejaVu Sans Mono.

## Turning it off, or choosing the folders

```csharp
new AppOptions(html) { SystemFonts = false };                 // packaged and app fonts only, the same on every machine
new AppOptions(html) { SystemFontFolders = ["/opt/myapp/fonts"] }; // exactly these folders instead of the system's
```

`ONEAPP_SYSTEM_FONTS=off` in the environment does the first without a code change. Use it for pixel comparisons: output with system fonts depends on what is installed. Only pages use system fonts; screens built from the element tree keep the app's and packaged fonts.

## Bundling a font

Fonts shipped with the app are always found and never depend on the machine: pass the file's bytes in `AppOptions.Fonts` (TrueType or OpenType, including a face of a collection), or declare `@font-face` in the page's CSS. The family name comes from the font file. An app font wins over an installed font of the same name.

```csharp
var fonts = new[] { File.ReadAllBytes("fonts/Body-Regular.ttf") };
using var host = AppHost.Create(new AppOptions(html) { Fonts = fonts });
```

Each file is TrueType, OpenType/CFF or a collection's first face; its family name comes from the file. A file the font reader cannot load (damaged, or a font that has no outline table at all) does not stop the app: it is skipped, a line naming its index in `AppOptions.Fonts` and the reason goes to standard error, and `AppHost.SkippedFonts` lists the index. The page falls back to the faces that did load.

## Seeing what is used

The harness verb `fonts` shapes an element's text the way the page does and reports each run's family and whether it is an installed font:

```
oneapp call fonts '{"selector":"#title"}'
oneapp call fonts '{"text":"日本","lang":"ja","family":"sans-serif"}'
```

`missing` counts characters no font has.

## Colour emoji

Emoji draw in colour with no further code. On a system that has a colour emoji font, that font draws them: Noto Color Emoji on Linux, Segoe UI Emoji on Windows, Apple Color Emoji on macOS. Reference `RecursiveAI.OneRender.Fonts.Emoji` and a system without one (a minimal container, a kiosk) gets Noto Color Emoji from the package instead; where the system font exists it wins, so the same text looks as native apps do. `AppOptions.SystemFonts = false` leaves only the packaged font.

A colour glyph keeps its own colours (the text `color` does not tint it), scales with the font size, and follows `opacity` like any other content. A sequence is one glyph in layout and in drawing: a keycap (`1` U+FE0F U+20E3), a skin tone, a flag, a ZWJ family. A variation selector never takes space: U+FE0F after a character with an emoji form asks for the colour face, U+FE0E for a text face, and CSS `font-variant-emoji` chooses the same per element (UTS #51). The GPU drawing and the CPU rasterizer (`capture --source raster`, PDF export) show the same picture at every display scale, in text, buttons, inputs and text areas; the caret and the selection are drawn around them as for any text.

| Format | Fonts | How it is drawn |
|---|---|---|
| `COLR` v0 and v1 with `CPAL` | Segoe UI Emoji, newer Noto builds | The engine turns each glyph into ordinary drawing items (clips, fills, gradients, transforms, groups with blend modes) and the window draws them like any other content. A composite mode a group cannot express (`src-in`, `xor`, ...) draws as `src-over`, and variable (`Var*`) paints use their default values. |
| `CBDT`/`CBLC` PNG strikes | Noto Color Emoji | A picture per glyph. |
| `sbix` PNG or JPEG strikes | Apple Color Emoji | A picture per glyph, from the smallest strike at least as large as the size drawn (the largest when none is). |
| `SVG ` documents | Some OpenType-SVG fonts | A picture per glyph, rendered at the size drawn. A glyph with no document draws as its outline. |

Pictures (the last three) go through the window's art atlas at the size they are drawn at, so 16 px text takes a few hundred bytes a glyph, not the 136 px strike. The cache is made once per face, glyph and pixel size and holds at most 2048 pictures and 24 MiB of pixels. When it is over either, the pictures that were not drawn in the current frame and were drawn least recently are dropped, down to three quarters of the budget, and their textures are freed; a glyph asked for again is made again. Pictures drawn in the current frame are never dropped.

## Big fonts

Fonts the app supplies in `AppOptions.Fonts` are limited to 64 MiB a file. Installed fonts are read under the engine's installed-font limits (512 MiB a file), which cover Apple Color Emoji (about 190 MB); the faces of a collection share one read of the file. A colour emoji font up to 48 MiB is read when the app starts, so it draws emoji ahead of the packaged symbol faces; a larger one (Apple's) is read the first time an emoji needs it, and until then text with emoji does not pay for it.

A text shadow of a colour glyph is not drawn. `font-palette` applies to `COLR` colours; `CPAL` labels are not read.

Known limits of the platform emoji fonts today: Apple Color Emoji forms its sequences (flags, families, keycaps, skin tones) with AAT tables the text engine does not read, so on macOS a flag or a family draws as its parts; an app that needs them referenced `RecursiveAI.OneRender.Fonts.Emoji` and gets Noto's, which the app prefers while Apple's collection is too large to read at start. Segoe UI Emoji has no flag glyphs (Windows shows the two letters, as its own apps do), gives U+FE0F a visible width, and its family sequences draw as one figure.
