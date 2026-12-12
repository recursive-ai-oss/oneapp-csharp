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

// <oneui-controls> shows the radio groups, sliders, progress bars, alerts, accordions, pagination and toggles on a themed page.
BrowserApp.Define("oneui-controls", _ => new ControlsGallery(), o =>
{
    o.ShadowDom = false;
    o.BoolParam("dark", (c, v) => c.Dark = v);
});

// <oneui-styled> shows kit components sized and hooked by their caller, on a short page whose dark theme fills the document (light DOM, so the
// page behind it is the document's).
BrowserApp.Define("oneui-styled", _ => new Styled.StyledPage(), o =>
{
    o.ShadowDom = false;
    o.BoolParam("dark", (c, v) => c.Dark = v);
});

// <oneui-layout> shows the sidebar, resizable panels, carousel, charts, input OTP, field, input group, button group, item, native select and typography on a themed page.
BrowserApp.Define("oneui-layout", _ => new GroupCPage(), o =>
{
    o.ShadowDom = false;
    o.BoolParam("dark", (c, v) => c.Dark = v);
    o.StringParam("show", (c, v) => c.Show = v);
});
