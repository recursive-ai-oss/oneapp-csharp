using System.Runtime.Versioning;
using OneApp.Browser;
using ShareSample;

[assembly: SupportedOSPlatform("browser")]

// <oneui-share> in a page.
BrowserApp.Define("oneui-share", _ => new SharePage(), o => o.ShadowDom = false);
