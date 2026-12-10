using System.Runtime.Versioning;
using MediaSample;
using OneApp.Browser;

[assembly: SupportedOSPlatform("browser")]

// <oneui-media> in a page: the same component the native sample shows. Its video and audio addresses come from the page.
BrowserApp.Define("oneui-media", _ => new MediaDemo("clip.mp4", "tone.mp3"), o => o.ShadowDom = false);

// The elements demo: the same component the native sample shows, for picture in picture, canPlayType, details, a popover and a dialog.
BrowserApp.Define("oneui-elements", _ => new ElementsDemo("clip.mp4"), o => o.ShadowDom = false);
