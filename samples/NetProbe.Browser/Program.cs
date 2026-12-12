using System.Runtime.Versioning;
using NetProbeSample;
using OneApp.Browser;

[assembly: SupportedOSPlatform("browser")]

// <oneui-netprobe server="http://127.0.0.1:4300"> in a page.
BrowserApp.Define("oneui-netprobe", _ => new NetProbePage(), o =>
{
    o.ShadowDom = false;
    o.StringParam("server", (c, v) => c.Server = v);
});
