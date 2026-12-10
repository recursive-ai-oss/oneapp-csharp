using System.Diagnostics;
using OnePlatform;

namespace OneApp.Harness;

// The verbs that read and set a window's state and place, and list the displays.
internal sealed partial class Verbs
{
    private Verb WindowStateVerb => new("window_state",
        "Reads, and with arguments sets, the window's state and place. Returns {state (normal, maximized or fullscreen), minimized, visible, focused, x, y, width, height (device pixels; x and y are 0 when canPlace is false), "
        + "normal (the rectangle restore returns to), scale, decoration (none, serverSide or clientSide), canPlace, canMinimize, canHide, display (the display the window is on, when the platform lists them), titleBarMoves, edgeResizes, titleBarToggles}. "
        + "'titleBarMoves' counts presses on an app-region: drag area that asked the window system to move the window; 'edgeResizes' counts presses on a frameless window's border that asked it to resize; "
        + "'titleBarToggles' counts double clicks that maximized or restored. Setting runs the app until the window system has agreed (up to a second). Errors: unavailable (the platform cannot: move on Wayland, hide on a real window).",
        Schema(Props(
            OneOf("state", "Make the window normal, maximized, fullscreen or minimized.", "normal", "maximized", "fullscreen", "minimized"),
            Prop("x", "integer", "Move the window's left edge here (screen pixels); needs 'y'.", ",\"minimum\":-1000000,\"maximum\":1000000"),
            Prop("y", "integer", "Move the window's top edge here (screen pixels); needs 'x'.", ",\"minimum\":-1000000,\"maximum\":1000000"),
            Prop("width", "integer", "Resize to this width in device pixels; needs 'height'.", ",\"minimum\":1,\"maximum\":16384"),
            Prop("height", "integer", "Resize to this height in device pixels; needs 'width'.", ",\"minimum\":1,\"maximum\":16384"),
            Prop("visible", "boolean", "Hide (false) or show (true) the window."),
            Prop("center", "boolean", "Center the window on its display (true)."))), true,
        a =>
        {
            var window = W;
            var wanted = a.Choice("state", "normal", "maximized", "fullscreen", "minimized");
            var x = a.Int("x", -1_000_000, 1_000_000);
            var y = a.Int("y", -1_000_000, 1_000_000);
            var width = a.Int("width", 1, 16384);
            var height = a.Int("height", 1, 16384);
            var visible = a.Bool("visible");
            var center = a.Bool("center");
            if ((x is null) != (y is null))
            {
                throw HarnessException.Invalid("'window_state': 'x' and 'y' go together.");
            }

            if ((width is null) != (height is null))
            {
                throw HarnessException.Invalid("'window_state': 'width' and 'height' go together.");
            }

            try
            {
                if (wanted is not null)
                {
                    Apply(window, wanted);
                }

                if (width is { } w && height is { } h)
                {
                    window.Resize(w, h);
                }

                if (x is { } px && y is { } py)
                {
                    window.MoveTo(px, py);
                }

                if (center == true)
                {
                    window.Center();
                }

                if (visible is { } show)
                {
                    if (show)
                    {
                        window.Show();
                    }
                    else
                    {
                        window.Hide();
                    }
                }
            }
            catch (WindowOperationUnavailableException ex)
            {
                throw new HarnessException("unavailable", ex.Message);
            }
            catch (ActivationUnavailableException ex)
            {
                throw new HarnessException("unavailable", ex.Message);
            }

            if (wanted is not null || width is not null || x is not null || center == true)
            {
                var clock = Stopwatch.StartNew();
                while (!Reached(window, wanted, width, height, x, y) && clock.ElapsedMilliseconds < 1000)
                {
                    _host.Step(10);
                }
            }

            Settle();
            using var o = new JsonOut();
            WriteWindowState(o.Writer, window);
            return new VerbResult(o.Finish());
        });

    private static void Apply(AppWindow window, string wanted)
    {
        switch (wanted)
        {
            case "normal":
                window.Restore();
                break;
            case "maximized":
                window.Maximize();
                break;
            case "fullscreen":
                window.Fullscreen = true;
                break;
            default:
                window.Minimize();
                break;
        }
    }

    private static bool Reached(AppWindow window, string? state, int? width, int? height, int? x, int? y) =>
        (state switch
        {
            null => true,
            "minimized" => window.IsMinimized,
            "normal" => window.State == OnePlatform.WindowState.Normal && !window.IsMinimized,
            "maximized" => window.State == OnePlatform.WindowState.Maximized,
            _ => window.State == OnePlatform.WindowState.Fullscreen,
        })
        && (width is null || (window.Window.Width == width && window.Window.Height == height))
        && (x is null || !window.CanPlace || (window.Window.X == x && window.Window.Y == y));

    private static void WriteWindowState(System.Text.Json.Utf8JsonWriter w, AppWindow window)
    {
        w.WriteStartObject();
        w.WriteString("state", window.State.ToString().ToLowerInvariant());
        w.WriteBoolean("minimized", window.IsMinimized);
        w.WriteBoolean("visible", window.IsVisible);
        w.WriteBoolean("focused", window.IsFocused);
        var b = window.Bounds;
        w.WriteNumber("x", b.X);
        w.WriteNumber("y", b.Y);
        w.WriteNumber("width", b.Width);
        w.WriteNumber("height", b.Height);
        var n = window.Placement;
        w.WriteStartObject("normal");
        w.WriteNumber("x", n.X);
        w.WriteNumber("y", n.Y);
        w.WriteNumber("width", n.Width);
        w.WriteNumber("height", n.Height);
        w.WriteEndObject();
        w.WriteNumber("scale", window.Scale);
        w.WriteNumber("zoom", window.Zoom);
        w.WriteString("decoration", window.Window.Decoration switch { DecorationKind.None => "none", DecorationKind.ServerSide => "serverSide", _ => "clientSide" });
        w.WriteBoolean("canPlace", window.CanPlace);
        w.WriteBoolean("canMinimize", window.CanMinimize);
        w.WriteBoolean("canHide", window.CanHide);
        if (window.Display is { } d)
        {
            w.WriteStartObject("display");
            WriteDisplayBody(w, d);
            w.WriteEndObject();
        }

        w.WriteNumber("titleBarMoves", window.TitleBarMoves);
        w.WriteNumber("edgeResizes", window.EdgeResizes);
        w.WriteNumber("titleBarToggles", window.TitleBarToggles);
        w.WriteEndObject();
    }

    private static void WriteDisplayBody(System.Text.Json.Utf8JsonWriter w, AppDisplay d)
    {
        w.WriteNumber("id", d.Id);
        w.WriteString("name", d.Name);
        w.WriteBoolean("primary", d.IsPrimary);
        w.WriteNumber("scale", d.Scale);
        WriteRect(w, "bounds", d.Bounds);
        WriteRect(w, "workArea", d.WorkArea);
    }

    private static void WriteRect(System.Text.Json.Utf8JsonWriter w, string name, ScreenRect r)
    {
        w.WriteStartObject(name);
        w.WriteNumber("x", r.X);
        w.WriteNumber("y", r.Y);
        w.WriteNumber("width", r.Width);
        w.WriteNumber("height", r.Height);
        w.WriteEndObject();
    }

    private Verb Displays => new("displays",
        "The desktop's screens, primary first: {displays: [{id, name, primary, scale, bounds, workArea}]} with rectangles in screen pixels. Empty where the window system gives a program no screen layout (Wayland).",
        Schema(string.Empty), false,
        a =>
        {
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteStartArray("displays");
            foreach (var d in _host.Displays)
            {
                w.WriteStartObject();
                WriteDisplayBody(w, d);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
