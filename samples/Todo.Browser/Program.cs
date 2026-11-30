using System.Runtime.Versioning;
using OneApp.Browser;
using TodoSample;

[assembly: SupportedOSPlatform("browser")]

// <oneui-todo heading="Todo"> in a page; its "added" event carries the new item's title.
BrowserApp.Define("oneui-todo", host => new TodoApp { Added = title => host.Emit("added", title) }, o => o
    .StringParam("heading", (c, v) => c.Heading = v)
    .Int32Param("seed", (c, n) => c.Seed(n)));

// The same component without a shadow root: it renders into the element itself and its styles apply to the page.
BrowserApp.Define("oneui-todo-light", _ => new TodoApp(), o =>
{
    o.ShadowDom = false;
    o.StringParam("heading", (c, v) => c.Heading = v);
});
