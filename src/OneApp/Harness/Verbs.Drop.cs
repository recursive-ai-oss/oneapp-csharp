using OnePlatform;

namespace OneApp.Harness;

// Drag and drop with other programs, for the headless backend: a drag from "another program" lands on the page, and a drag the page started
// reaches the system is read and ended. On a real backend the same verbs use the platform's real drag path only where it can be injected.
internal sealed partial class Verbs
{
    private Verb DropIn => new("os_drop",
        "Drags something from another program over the window and, by default, drops it: files (absolute paths), text, html or links, at the element's centre or x, y. The page sees dragenter, dragover and drop as for a real drag, and the result says what it answered: "
        + "{accepted, result, over{x,y}}, each one of 'none', 'copy', 'move' or 'link' ('result' is what the drop did; it is only there after a drop). 'allowed' lists what the source permits (default copy and move). Headless windows only.",
        Schema(Props(SelectorProp, IndexProp, PointProps,
            Prop("files", "array", "Absolute paths of files or folders to drag.", ",\"items\":{\"type\":\"string\"}"),
            Prop("text", "string", "Plain text to drag."), Prop("html", "string", "An HTML fragment to drag."),
            Prop("urls", "array", "Links to drag.", ",\"items\":{\"type\":\"string\"}"),
            Prop("allowed", "array", "What the source permits: 'copy', 'move', 'link' (default copy and move).", ",\"items\":{\"type\":\"string\",\"enum\":[\"copy\",\"move\",\"link\"]}"),
            OneOf("end", "How the drag ends: 'drop' (default), 'leave' (it moves out again) or 'hover' (it stays over the window).", "drop", "leave", "hover"))), true,
        a =>
        {
            var data = new DragData { Text = a.String("text"), Html = a.String("html") };
            foreach (var file in a.StringList("files") ?? [])
            {
                if (!Path.IsPathRooted(file))
                {
                    throw HarnessException.Invalid($"'os_drop': '{file}' is not an absolute path.");
                }

                data.Files.Add(file);
            }

            foreach (var url in a.StringList("urls") ?? [])
            {
                data.Urls.Add(url);
            }

            if (data.IsEmpty)
            {
                throw HarnessException.Invalid("'os_drop' needs 'files', 'text', 'html' or 'urls'.");
            }

            var allowed = DragActions.None;
            foreach (var name in a.StringList("allowed") ?? ["copy", "move"])
            {
                allowed |= ActionOf(name);
            }

            if (allowed == DragActions.None)
            {
                throw HarnessException.Invalid("'os_drop': 'allowed' must name at least one of copy, move, link.");
            }

            var end = a.Choice("end", "drop", "leave", "hover") ?? "drop";
            var (x, y, _) = Target(a, needVisible: false);
            var hooks = W.Window.TestHooks;
            var s = Scale;
            if (!W.Window.IsDragTargetSupported || !hooks.DragEnter(data, allowed, (float)(x * s) + OriginX, (float)(y * s) + OriginY))
            {
                throw new HarnessException("unavailable", "This window takes no drags (the harness injects drags into headless windows only, and the window must accept drops).");
            }

            _host.Step(0);
            hooks.DragOver((float)((x + 1) * s) + OriginX, (float)((y + 1) * s) + OriginY);
            _host.Step(0);
            var accepted = hooks.DragAnswer;
            DragActions? result = null;
            if (end == "drop")
            {
                hooks.Drop((float)((x + 1) * s) + OriginX, (float)((y + 1) * s) + OriginY);
                for (var i = 0; i < 4; i++)
                {
                    _host.Step(0);
                }

                result = hooks.DropResult ?? DragActions.None;
            }
            else if (end == "leave")
            {
                hooks.DragLeave();
                _host.Step(0);
            }

            Settle();
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteString("accepted", NameOf(accepted));
            if (result is { } done)
            {
                w.WriteString("result", NameOf(done));
            }

            w.WriteStartObject("over");
            w.WriteNumber("x", Math.Round(x, 2));
            w.WriteNumber("y", Math.Round(y, 2));
            w.WriteEndObject();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb DragOut => new("os_drag_out",
        "Reads the drag the page handed to the system (a draggable element dragged past the window's edge with 'drag' and a 'toX' or 'toY' outside the window) and, with 'finish', ends it as a target would. "
        + "Result {started, text?, html?, files[], urls[], allowed[]} ('started' false when the page has handed over no drag). 'finish' is the action the target took: 'copy', 'move', 'link' or 'none' (cancelled); the page then gets dragend with it. Headless windows only.",
        Schema(Props(OneOf("finish", "End the drag with this action.", "copy", "move", "link", "none"))), true,
        a =>
        {
            var hooks = W.Window.TestHooks;
            var started = hooks.StartedDrag;
            var allowed = hooks.StartedDragAllowed;
            var finish = a.Choice("finish", "copy", "move", "link", "none") ?? "";
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteBoolean("started", started is not null);
            if (started is not null)
            {
                if (started.Text is { } text)
                {
                    w.WriteString("text", text);
                }

                if (started.Html is { } html)
                {
                    w.WriteString("html", html);
                }

                w.WriteStartArray("files");
                foreach (var file in started.Files)
                {
                    w.WriteStringValue(file);
                }

                w.WriteEndArray();
                w.WriteStartArray("urls");
                foreach (var url in started.Urls)
                {
                    w.WriteStringValue(url);
                }

                w.WriteEndArray();
                w.WriteStartArray("allowed");
                foreach (var name in ActionNames)
                {
                    if ((allowed & ActionOf(name)) != 0)
                    {
                        w.WriteStringValue(name);
                    }
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
            var json = o.Finish();
            if (started is not null && finish.Length > 0)
            {
                hooks.CompleteDrag(ActionOf(finish));
                for (var i = 0; i < 4; i++)
                {
                    _host.Step(0);
                }

                Settle();
            }

            return new VerbResult(json);
        });

    private static readonly string[] ActionNames = ["copy", "move", "link"];

    private static DragActions ActionOf(string name) => name switch
    {
        "copy" => DragActions.Copy,
        "move" => DragActions.Move,
        "link" => DragActions.Link,
        _ => DragActions.None,
    };

    private static string NameOf(DragActions action) => action switch
    {
        DragActions.Copy => "copy",
        DragActions.Move => "move",
        DragActions.Link => "link",
        _ => "none",
    };
}
