using System.Runtime.Versioning;
using DeviceSample;
using OneApp.Browser;

[assembly: SupportedOSPlatform("browser")]

// <oneui-device> in a page.
BrowserApp.Define("oneui-device", _ => new DevicePage(), o => o.ShadowDom = false);
