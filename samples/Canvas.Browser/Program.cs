using System.Runtime.Versioning;
using CanvasSample;
using OneApp.Browser;

[assembly: SupportedOSPlatform("browser")]

// <oneui-canvas> in a page: the same component the native sample shows.
BrowserApp.Define("oneui-canvas", _ => new CanvasDemo(), o => o.ShadowDom = false);
