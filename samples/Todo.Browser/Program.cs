using System.Runtime.Versioning;
using OneApp.Browser;
using TodoSample;

[assembly: SupportedOSPlatform("browser")]

// <oneui-todo heading="Todo"> in a page; its "added" event carries the new item's title.
// A shell that shows the element in a window gets the title of the last item added.
BrowserApp.Define("oneui-todo", host => new TodoApp { Added = title => { host.Emit("added", title); OsWindowEvents.SetTitle(host, "Todo: " + title); } }, o => o
    .StringParam("heading", (c, v) => c.Heading = v)
    .StringParam("ping", (c, v) => { if (v.Length > 0) { _ = c.PingAsync(v); } })
    .Int32Param("seed", (c, n) => c.Seed(n)));

// The same component without a shadow root: it renders into the element itself and its styles apply to the page.
BrowserApp.Define("oneui-todo-light", _ => new TodoApp(), o =>
{
    o.ShadowDom = false;
    o.StringParam("heading", (c, v) => c.Heading = v);
});

// A tab strip with roving focus and an inline SVG icon: exercises focus from code and SVG elements in the bridge.
BrowserApp.Define("oneui-roving", _ => new RovingTabs());
