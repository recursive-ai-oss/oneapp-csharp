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

// <oneui-calendars> shows the calendars and date pickers on a themed page.
BrowserApp.Define("oneui-calendars", _ => new CalendarGallery(), o =>
{
    o.ShadowDom = false;
    o.BoolParam("dark", (c, v) => c.Dark = v);
    o.StringParam("show", (c, v) => c.Show = v);
});

// <oneui-menus> shows the sheet, drawer, hover card, context menu, menubar, navigation menu, command palette and combobox on a themed page.
BrowserApp.Define("oneui-menus", _ => new GroupBPage(), o =>
{
    o.ShadowDom = false;
    o.BoolParam("dark", (c, v) => c.Dark = v);
    o.StringParam("show", (c, v) => c.Show = v);
});
