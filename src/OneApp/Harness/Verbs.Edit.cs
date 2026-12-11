using OneApp.Rendering;

namespace OneApp.Harness;

// Verbs for the edit menus and touch selection: a long press as a finger gives it, and the menu that follows, whether it is the system's, a floating
// phone menu or one the app drew.
internal sealed partial class Verbs
{
    private Verb LongPress => new("long_press",
        "Presses and holds like a finger: touch down at the element's centre (or x, y), wait for the system's long-press delay (or 'holdMs'), then lift. In a text field or selectable text that selects the word and shows the selection handles and the edit menu; "
        + "the result carries the same state 'edit_menu' reports. Fails with 'obscured' when something else covers the point.",
        Schema(SelectorProp + "," + IndexProp + "," + PointProps + "," + Prop("holdMs", "integer", "How long the finger stays down (default: the long-press delay plus 80 ms, at most 5000).", ",\"minimum\":0,\"maximum\":5000")), true,
        a =>
        {
            var (x, y, el) = Target(a, needVisible: true);
            var hold = a.Int("holdMs", 0, 5000) ?? (int)(OnePlatform.PlatformInput.LongPressTimeout.TotalMilliseconds + 80);
            var inj = _host.Platform.Injector;
            var id = W.Window.Id;
            var s = Scale;
            inj.TouchDown(id, 1, (float)(x * s) + OriginX, (float)(y * s) + OriginY);
            _host.Step(0);
            var until = Environment.TickCount64 + hold;
            while (Environment.TickCount64 < until)
            {
                _host.Step((int)Math.Clamp(until - Environment.TickCount64, 1, 20));
            }

            inj.TouchUp(id, 1, (float)(x * s) + OriginX, (float)(y * s) + OriginY);
            Settle();
            return PointResult(x, y, el, WriteEditState);
        });

    private Verb EditMenuVerb => new("edit_menu",
        "Reports the edit menu and the selection handles, or picks from the menu. The menu is whatever is open: the system's context menu (Windows, macOS), the floating Cut/Copy/Paste menu of a phone, or the popup the app draws (Linux, a desktop touch screen). "
        + "With action 'choose' and 'item' (a row's label, such as 'Copy') it picks that row as a click or tap does and returns the state afterwards. Handles are in CSS pixels, the bottom of the line where each end of the selection stands.",
        Schema(Props(
            OneOf("action", "What to do (default get).", "get", "choose"),
            Prop("item", "string", "The row's label for 'choose', compared without regard to case."))), true,
        a =>
        {
            var action = a.Choice("action", "get", "choose") ?? "get";
            if (action == "choose")
            {
                var item = a.RequiredString("item");
                var menu = W.OpenEditMenu() ?? throw new HarnessException("no_menu", "No edit menu is open. Right-click a field or long-press text first.");
                var row = menu.Rows.FirstOrDefault(r => string.Equals(r.Label, item, StringComparison.OrdinalIgnoreCase))
                    ?? throw new HarnessException("no_match", $"The open menu has no row '{item}'. Rows: {string.Join(", ", menu.Rows.Select(r => r.Label))}.");
                if (!W.ChooseEditMenuRow(menu, row))
                {
                    throw new HarnessException("disabled", $"The row '{row.Label}' is disabled.");
                }

                Settle();
                Settle();
            }

            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            WriteEditFields(o.Writer);
            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private void WriteEditState(System.Text.Json.Utf8JsonWriter w)
    {
        w.WriteStartObject("edit");
        WriteEditFields(w);
        w.WriteEndObject();
    }

    private void WriteEditFields(System.Text.Json.Utf8JsonWriter w)
    {
        var screen = W.Screen;
        var context = screen.EditContextNow();
        var menu = W.OpenEditMenu();
        w.WriteString("kind", (menu is not null && screen.ImageMenuOpen ? EditKind.Image : context.Kind).ToString().ToLowerInvariant());
        w.WriteString("selectedText", screen.EditSelectedText(context));
        w.WriteBoolean("menuOpen", menu is not null);
        if (menu is not null)
        {
            w.WriteString("source", menu.Source);
            w.WriteString("menuKind", menu.Kind);
            w.WriteStartArray("items");
            foreach (var r in menu.Rows)
            {
                w.WriteStartObject();
                w.WriteString("label", r.Label);
                w.WriteBoolean("enabled", r.Enabled);
                w.WriteString("shortcut", r.Shortcut);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        var handles = screen.TouchHandles;
        w.WriteBoolean("handlesShown", handles is not null && screen.TouchSelectionActive);
        if (handles is { } h)
        {
            var s = Scale;
            WriteHandle(w, "start", h.Start, s);
            WriteHandle(w, "end", h.End, s);
        }
    }

    private static void WriteHandle(System.Text.Json.Utf8JsonWriter w, string name, (float X, float Y, float H) h, double scale)
    {
        w.WriteStartObject(name);
        w.WriteNumber("x", Math.Round(h.X / scale, 1));
        w.WriteNumber("y", Math.Round(h.Y / scale, 1));
        w.WriteNumber("height", Math.Round(h.H / scale, 1));
        w.WriteEndObject();
    }
}
