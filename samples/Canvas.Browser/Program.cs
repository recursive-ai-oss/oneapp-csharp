using System.Runtime.Versioning;
using CanvasSample;
using OneApp.Browser;

[assembly: SupportedOSPlatform("browser")]

// <oneui-canvas> in a page: the same component the native sample shows.
BrowserApp.Define("oneui-canvas", _ => new CanvasDemo(), o => o.ShadowDom = false);

// <oneui-canvas-sheet>: one cell per feature of the second canvas stream.
BrowserApp.Define("oneui-canvas-sheet", _ => new CanvasSheet(), o => o.ShadowDom = false);
