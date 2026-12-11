using System.Text.Json;
using OneApp.Navigation;

namespace OneApp.Harness;

// Screen navigation: read the router's state and move it the way the app's own code or the system's back gesture would.
internal sealed partial class Verbs
{
    private Verb RouteVerb => new("route",
        "Reads or moves the app's router (AppOptions.Router). With no 'action' it only reports. 'push', 'replace' and 'reset' take a 'url' (a path with an optional query); 'back' and 'forward' move one entry; "
        + "'system_back' sends the system's back gesture (an open dialog or menu closes first); 'goto' takes an entry 'id' from the stack. Returns {\"moved\": bool, \"current\": entry, \"stack\": [entry...], \"forward\": [entry...], \"canGoBack\", \"canGoForward\"} "
        + "where an entry is {\"id\", \"name\", \"path\", \"url\", \"title\"?, \"params\", \"query\"}. Errors with 'unavailable' when the app has no router.",
        Schema(Props(OneOf("action", "What to do.", "push", "replace", "reset", "back", "forward", "system_back", "goto"), Prop("url", "string", "The URL for push, replace and reset, such as '/deployments/42?tab=logs'."), Prop("id", "integer", "An entry id for goto."))), true,
        a =>
        {
            var router = _host.Router ?? throw new HarnessException("unavailable", "The app has no router: set AppOptions.Router.");
            var action = a.Choice("action", "push", "replace", "reset", "back", "forward", "system_back", "goto");
            var moved = false;
            try
            {
                switch (action)
                {
                    case "push": moved = router.Push(a.RequiredString("url")); break;
                    case "replace": moved = router.Replace(a.RequiredString("url")); break;
                    case "reset": moved = router.Reset(a.RequiredString("url")); break;
                    case "back": moved = router.Back(); break;
                    case "forward": moved = router.Forward(); break;
                    case "goto": moved = router.GoTo(a.Int("id", 0, int.MaxValue) ?? throw HarnessException.Invalid("'route' needs 'id' for goto.")); break;
                    case "system_back": moved = SystemBack(); break;
                }
            }
            catch (ArgumentException ex)
            {
                throw HarnessException.Invalid(ex.Message);
            }

            if (action is not null)
            {
                Settle();
            }

            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteBoolean("moved", moved);
            w.WritePropertyName("current");
            WriteEntry(w, router.Current);
            w.WriteStartArray("stack");
            foreach (var e in router.Stack)
            {
                WriteEntry(w, e);
            }

            w.WriteEndArray();
            w.WriteStartArray("forward");
            foreach (var e in router.ForwardEntries)
            {
                WriteEntry(w, e);
            }

            w.WriteEndArray();
            w.WriteBoolean("canGoBack", router.CanGoBack);
            w.WriteBoolean("canGoForward", router.CanGoForward);
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    // The system's back gesture goes through the window, so an open dialog takes it before the router does.
    private bool SystemBack()
    {
        var before = _host.Router?.Current.Id;
        _host.Platform.Injector.Back(W.Window.Id);
        Settle();
        return before != _host.Router?.Current.Id;
    }

    private static void WriteEntry(Utf8JsonWriter w, RouteEntry e)
    {
        w.WriteStartObject();
        w.WriteNumber("id", e.Id);
        w.WriteString("name", e.Name);
        w.WriteString("path", e.Path);
        w.WriteString("url", e.Url);
        if (e.Title is { } title)
        {
            w.WriteString("title", title);
        }

        w.WriteStartObject("params");
        foreach (var (k, v) in e.Parameters)
        {
            w.WriteString(k, v);
        }

        w.WriteEndObject();
        w.WriteStartObject("query");
        foreach (var (k, v) in e.QueryValues)
        {
            w.WriteString(k, v);
        }

        w.WriteEndObject();
        w.WriteEndObject();
    }
}
