using System.Runtime.Versioning;
using OneApp.Browser;
using OneApp.Kit.Gallery;

[assembly: SupportedOSPlatform("browser")]

// <oneui-edges> shows triggers pinned against the window's edges (light DOM, so its fixed positions are the page's).
BrowserApp.Define("oneui-edges", _ => new EdgeDemo(), o =>
{
    o.ShadowDom = false;
    o.BoolParam("dark", (c, v) => c.Dark = v);
});
