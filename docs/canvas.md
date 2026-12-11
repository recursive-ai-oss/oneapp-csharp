# Canvas 2D in OneApp

A component draws on a `<canvas>` with OneUI's `CanvasContext2D` (see OneUI's `docs/canvas.md` for the API and the command stream). OneApp answers that stream natively and in the browser. This page says what each backend does with the second stream version.

## Native

The commands are replayed onto a premultiplied RGBA bitmap per canvas; the page shows the bitmap as the element's content, drawn only when it changes.

| Feature | Native behaviour |
|---|---|
| Live gradients and patterns | One object per id: a stop added or a transform set after the style was assigned applies to the draws that follow, in the current state and in every saved state. |
| Text state | Text is shaped with the font's kerning, ligatures and features, and reordered per UAX #9 (below). `fontKerning: none` and `textRendering: optimizeSpeed` turn kerning off; optimizeSpeed and any letter spacing also turn ligatures off. `fontStretch` sets a variable font's `wdth` axis (a face without one keeps its width). `fontVariantCaps` turns on the font's `smcp`, `pcap`, `unic` or `titl` features (and `c2sc`, `c2pc`); small capitals a font lacks are made from capitals at 70% of the size. `lang` selects the language's forms (`inherit` takes the canvas element's `lang`). |
| `roundRect` | Elliptical corners. |
| Bidirectional text | `direction` (`inherit` takes the canvas element's `dir`) sets the paragraph level; the text is split into runs by embedding level, each run is shaped in its own direction and the runs are placed in the order UAX #9 rule L2 gives. `textAlign` start and end follow the direction. |
| Fonts | The `font` shorthand resolves as it does for the page's CSS (HTML Standard §4.12.5.1.4), through the same font catalog as the document: installed fonts by name, `@font-face` fonts the page loaded, the generic families, and per-character fallback to the first font that has the character, so Arabic, CJK, Devanagari, Thai and the like draw, shape and measure as the DOM's text does. A list without a generic family ends in the default serif. Colour emoji stored as bitmaps or SVG (the system's emoji font, or the packaged one) draw in their own colours with `fillText`; colour glyphs of `COLR` (version 0 layers and version 1 paint graphs) draw in the first palette through the engine's colour glyph drawing, as the same glyph draws in page text, with the fill style (when a plain colour, else black) for layers that use the text colour, and `strokeText` outlines every colour glyph. Faces with no italic get a synthesized slant; synthesized bold is not drawn. `measureText` reads the same shaped glyphs it draws: `actualBoundingBox*` is their ink, `fontBoundingBox*` and the em box come from the first available font. |
| `drawFocusIfNeeded` | A 5-pixel `#101010` ring around the path with its corners rounded (about 6 pixels outside, nearly square inside, as the browser draws it), when the element has focus. The engine does not render a canvas's fallback content, so it cannot focus it: an element inside a canvas that the page asked to focus holds focus until the engine's own focus moves elsewhere (Tab does not reach it). The bounds the canvas recorded for the element are its box in the accessibility tree. |
| `alpha: false` | The bitmap starts opaque black and everything is composited over it. `willReadFrequently`, `desynchronized` and `colorSpace` are hints: the bitmap is always sRGB, in memory. |
| `filter` | `blur`, `brightness`, `contrast`, `drop-shadow`, `grayscale`, `hue-rotate`, `invert`, `opacity`, `saturate` and `sepia` in order, applied to the shape before its shadow, alpha, clip and operator. Lengths do not follow the canvas transform. `url()` leaves the picture unchanged. |
| `toDataURL`, `toBlob` | `image/png`, `image/jpeg` (quality 0.92 by default, transparent areas black) and `image/webp` (0.8); another type is PNG. |
| `getImageData` | Answers for a canvas nothing was drawn on (transparent black, or black when opaque), and for rectangles that reach outside the bitmap (transparent black there). |

All 26 composite operations are done, including `hue`, `saturation`, `color` and `luminosity` (Compositing and Blending 1 §11).

## Browser

Every command is replayed on the element's own 2D context, so the browser draws it. The context is created with the frame's settings (`alpha`, `colorSpace`, `willReadFrequently`, `desynchronized`), gradients and patterns are one real object per id, `drawFocusIfNeeded` is called on the real context with the real element, and `toDataURL` and `toBlob` are the element's own.

## Checking against a browser

`samples/Canvas` (`Canvas --stream <png>`) draws one cell per feature and saves the bitmaps; `samples/Canvas.Browser` publishes the same component as `<oneui-canvas-sheet>`; `tools/web/run-canvas-sheet.mjs` loads it in headless Chrome and saves the browser's bitmap; `Canvas --diff <native.png> <chrome.png>` prints the difference per cell. `Canvas --serve` keeps the same sheet in a headless window for the harness: `oneapp click "#encode"` then `oneapp capture` shows the encoders' answers, as the browser run does. Text differs only by the fonts each side finds and by anti-aliasing; shapes, gradients, filters and the focus ring agree to anti-aliasing.
