using System.Runtime.Versioning;
using MediaSample;
using OneApp.Browser;

[assembly: SupportedOSPlatform("browser")]

// <oneui-media> in a page: the same component the native sample shows. Its video and audio addresses come from the page.
BrowserApp.Define("oneui-media", _ => new MediaDemo("clip.mp4", "tone.mp3"), o => o.ShadowDom = false);
