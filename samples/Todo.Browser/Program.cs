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

// A typed script element in a template: the page's own x-player gets typed property values, and the component reaches the element's proxy.
BrowserApp.Define("oneui-player", _ => new PlayerStage(), o => o.ElementProxies = host => new PlayerProxies(host));

// Defined once in a registry (which a native host reads too) and as a custom element.
BrowserApp.Define(OneUI.Components.ComponentRegistry.Default, "oneui-roving2", () => new RovingTabs());

BrowserApp.Define("oneui-events", _ => new EventsStage { Log = "" });

// Window and document listeners: resize, visibilitychange and a key at the window.
BrowserApp.Define("oneui-window", _ => new WindowStage());

// What a script runtime reads while the host is made: the element and the node its component renders into, in shadow and light mode.
BrowserApp.Define("oneui-probe", host => new HostProbe(host, ProbeSeen.Last), o => o.ElementProxies = host => { ProbeSeen.Last = HostProbe.Describe(host); return new NoProxies(); });
BrowserApp.Define("oneui-probe-light", host => new HostProbe(host, ProbeSeen.Last), o =>
{
    o.ShadowDom = false;
    o.ElementProxies = host => { ProbeSeen.Last = HostProbe.Describe(host); return new NoProxies(); };
});

internal static class ProbeSeen
{
    public static string Last = "";
}

internal sealed class NoProxies : OneUI.Components.IElementProxyHost
{
    public object GetProxy(int node, string tag) => throw new NotSupportedException();
}
