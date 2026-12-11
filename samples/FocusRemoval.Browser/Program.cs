using System.Runtime.Versioning;
using FocusRemovalSample;
using OneApp.Browser;

[assembly: SupportedOSPlatform("browser")]

// <oneui-focus-removal> in a page.
BrowserApp.Define("oneui-focus-removal", _ => new FocusRemoval(), o => o.ShadowDom = false);
