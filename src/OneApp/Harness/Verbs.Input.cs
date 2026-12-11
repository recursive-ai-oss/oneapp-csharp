using System.Globalization;
using System.Text.Json;
using OnePlatform;
using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp.Harness;

// Input verbs inject into the window's own event queue (OnePlatform's InputInjector), the way a device would, so the page reacts to
// pointer moves, presses, wheel steps, keys and text exactly as for a person.
internal sealed partial class Verbs
{
    private const string PointProps = "\"x\":{\"type\":\"number\",\"description\":\"Pointer x in CSS px of the window's client area (use with y instead of selector).\"},\"y\":{\"type\":\"number\",\"description\":\"Pointer y in CSS px.\"}";

    private (double X, double Y, Node Element) Target(HarnessArgs a, bool needVisible)
    {
        var selector = a.String("selector");
        var index = a.Int("index", 0, int.MaxValue) ?? 0;
        var x = a.Number("x");
        var y = a.Number("y");
        if (selector is not null)
        {
            if (x is not null || y is not null)
            {
                throw HarnessException.Invalid("Pass a selector or x and y, not both.");
            }

            var el = Find(selector, index, out _);
            ScrollIntoViewShown(el);
            if (BoxOf(el) is not { } box)
            {
                throw new HarnessException("not_visible", $"'{selector}' has no box on the page (display:none, or not laid out).");
            }

            var (cx, cy) = AimPoint(el) ?? (box.X + (box.Width / 2), box.Y + (box.Height / 2));
            if (needVisible)
            {
                var hit = Page.ElementFromPoint(cx, cy);
                if (hit.IsNull || (hit != el && !el.Contains(hit)))
                {
                    var by = hit.IsNull
                        ? "nothing: the point is outside the page's visible area (a soft keyboard leaves less of it), and no scrolling container could bring the box in"
                        : Describe(hit);
                    throw new HarnessException("obscured", $"'{selector}' is covered at its centre ({cx:0.#}, {cy:0.#}) by {by}; a person could not click it there.");
                }
            }

            Pin(el);
            Snapshot(el);
            return (cx, cy, el);
        }

        if (x is null || y is null)
        {
            throw HarnessException.Invalid($"Pass 'selector', or both 'x' and 'y'.");
        }

        // The element under that point is what a person would be clicking, so the result describes it as it does for a selector.
        var under = Page.ElementFromPoint(x.Value, y.Value);
        if (!under.IsNull)
        {
            Pin(under);
        }

        Snapshot(under);
        return (x.Value, y.Value, under);
    }

    // A component page is edited in place, and each flush hands out fresh node handles; the one a verb found before its input ran is stale
    // afterwards. The mutable node it stands for is not, so the result is written from that.
    private RecursiveAI.OneHtml.Mutation.MutableNode _pinned;

    private void Pin(Node el)
    {
        try
        {
            _pinned = Page.MutableNodeOf(el);
        }
        catch (InvalidOperationException)
        {
            _pinned = default;
        }
    }

    private Node Unpin(Node el)
    {
        var pinned = _pinned;
        _pinned = default;
        if (pinned.IsNull)
        {
            return el;
        }

        if (W.IsClosed || _host.IsClosed)
        {
            // The input closed the window (a menu item, a dialog's button): its page can no longer be asked for the element.
            return default;
        }

        try
        {
            return pinned.IsStale ? default : Page.NodeOf(pinned);
        }
        catch (ArgumentException)
        {
            return default;
        }
    }

    private void MoveTo(double cssX, double cssY)
    {
        var s = Scale;
        _host.Platform.Injector.PointerMove(W.Window.Id, (float)(cssX * s) + OriginX, (float)(cssY * s) + OriginY);
        _host.Step(0);
    }

    private static MouseButton ButtonOf(string? name) => name switch
    {
        "middle" => MouseButton.Middle,
        "right" => MouseButton.Right,
        _ => MouseButton.Left,
    };

    private VerbResult Clicks(HarnessArgs a, int count)
    {
        var button = ButtonOf(a.Choice("button", "left", "middle", "right"));
        var (x, y, el) = Target(a, needVisible: true);
        MoveTo(x, y);
        var inj = _host.Platform.Injector;
        for (var i = 0; i < count; i++)
        {
            inj.PointerButton(W.Window.Id, button, true);
            inj.PointerButton(W.Window.Id, button, false);
        }

        Settle();
        return PointResult(x, y, el);
    }

    // What the page looked like when the pointer arrived, so a result can say what the input did and not only how things ended up:
    // the element as it was under the pointer (a click that opens a dialog covers its own button), the focus, the overlays and the windows.
    private sealed record PointSnapshot(string? ElementJson, string? Focus, Dictionary<string, int> Overlays, int Windows);

    private PointSnapshot? _before;

    private const string OverlaySelector = "dialog, [role=dialog], [role=alertdialog], [role=menu], [role=listbox], [role=tooltip]";

    private Dictionary<string, int> OverlayCounts()
    {
        var counts = new Dictionary<string, int>();
        foreach (var n in FindAll(OverlaySelector))
        {
            if (!IsVisible(n))
            {
                continue;
            }

            var role = n.GetAttribute("role") ?? "dialog";
            counts[role] = counts.GetValueOrDefault(role) + 1;
        }

        return counts;
    }

    private void Snapshot(Node el)
    {
        string? json = null;
        if (!el.IsNull)
        {
            using var o = new JsonOut();
            WriteElement(o.Writer, el, full: false);
            json = o.Finish();
        }

        var focused = Page.FocusedElement;
        _before = new PointSnapshot(json, focused.IsNull ? null : Describe(focused), OverlayCounts(), _host.Windows.Count);
    }

    private VerbResult PointResult(double x, double y, Node el, Action<System.Text.Json.Utf8JsonWriter>? extra = null)
    {
        el = Unpin(el);
        var before = _before;
        _before = null;
        using var o = new JsonOut();
        var w = o.Writer;
        w.WriteStartObject();
        w.WriteStartObject("at");
        w.WriteNumber("x", Math.Round(x, 2));
        w.WriteNumber("y", Math.Round(y, 2));
        w.WriteEndObject();
        // "element" is the element as the pointer found it, before the input ran. What the input did is under "effect".
        if (before?.ElementJson is { } pre)
        {
            w.WritePropertyName("element");
            w.WriteRawValue(pre);
        }

        w.WriteStartObject("effect");
        // A click that picks a menu item, closes a dialog or quits the app closes the window it was sent to, so there is no element left to describe.
        if (W.IsClosed || _host.IsClosed)
        {
            w.WriteBoolean("windowClosed", true);
        }
        else
        {
            var focus = Page.FocusedElement;
            var focusNow = focus.IsNull ? null : Describe(focus);
            w.WriteBoolean("focusMoved", focusNow != before?.Focus);
            w.WriteString("focus", focusNow);
            var opened = new List<string>();
            var closed = new List<string>();
            var now = OverlayCounts();
            var was = before?.Overlays ?? [];
            foreach (var (role, count) in now)
            {
                if (count > was.GetValueOrDefault(role))
                {
                    opened.Add(role);
                }
            }

            foreach (var (role, count) in was)
            {
                if (count > now.GetValueOrDefault(role))
                {
                    closed.Add(role);
                }
            }

            w.WriteStartArray("opened");
            opened.ForEach(w.WriteStringValue);
            w.WriteEndArray();
            w.WriteStartArray("closed");
            closed.ForEach(w.WriteStringValue);
            w.WriteEndArray();
            w.WriteNumber("windowsOpened", Math.Max(0, _host.Windows.Count - (before?.Windows ?? 0)));
            // The pointer shape the window shows now (the CSS keyword), as the page under the pointer asked for it.
            w.WriteString("cursor", CursorMapping.Keyword(W.Window.Cursor));
            w.WriteBoolean("cursorHidden", W.Window.CursorHidden);
            if (!el.IsNull)
            {
                // The element after the input: gone, still there, or covered (by what).
                var box = BoxOf(el);
                w.WriteStartObject("elementNow");
                w.WriteString("text", Clip(TextOf(el), 200));
                w.WriteBoolean("visible", IsVisible(el));
                w.WriteBoolean("hittable", IsHittable(el));
                if (box is { } b && !IsHittable(el))
                {
                    var (hx, hy) = AimPoint(el) ?? (b.X + (b.Width / 2), b.Y + (b.Height / 2));
                    var hit = Page.ElementFromPoint(hx, hy);
                    w.WriteString("coveredBy", hit.IsNull ? null : Describe(hit));
                }

                w.WriteEndObject();
            }
            else if (before?.ElementJson is not null)
            {
                w.WriteBoolean("elementRemoved", true);
            }
        }

        w.WriteEndObject();
        extra?.Invoke(w);
        w.WriteEndObject();
        return new VerbResult(o.Finish());
    }

    private const string ClickSchemaProps = SelectorProp + "," + IndexProp + "," + PointProps + ",\"button\":{\"type\":\"string\",\"enum\":[\"left\",\"middle\",\"right\"],\"description\":\"Mouse button (default left).\"}";

    private Verb Click => new("click",
        "Clicks like a person: scrolls the element into view, moves the pointer to its centre, presses and releases. Fails with 'obscured' when something else covers that point. Pass a selector, or x and y.",
        Schema(ClickSchemaProps), true, a => Clicks(a, 1));

    private Verb DoubleClick => new("double_click",
        "Two quick clicks at the element's centre (or at x, y).",
        Schema(ClickSchemaProps), true, a => Clicks(a, 2));

    private Verb CursorVerb => new("cursor",
        "Reports the pointer shape the window shows now (the CSS cursor keyword the page under the pointer asked for) and whether the cursor is hidden, without moving the pointer. After click, hover and the other pointer verbs, the same two values are in effect.cursor and effect.cursorHidden.",
        Schema(""), false,
        _ =>
        {
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteString("cursor", CursorMapping.Keyword(W.Window.Cursor));
            w.WriteBoolean("cursorHidden", W.Window.CursorHidden);
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb Hover => new("hover",
        "Moves the pointer to the element's centre (or to x, y) without pressing, so :hover styles, tooltips and transitions start. Use 'wait' to let a transition finish.",
        Schema(SelectorProp + "," + IndexProp + "," + PointProps), true,
        a =>
        {
            var (x, y, el) = Target(a, needVisible: false);
            MoveTo(x, y);
            Settle();
            return PointResult(x, y, el);
        });

    private Verb Wheel => new("wheel",
        "Turns the mouse wheel over the element's centre (or x, y). Amounts are notches: positive dy scrolls the page down, positive dx right. 'modifiers' (such as Shift or Ctrl+Shift) holds those keys during the turn: Shift turns a vertical wheel into a horizontal scroll, and a page's wheel handler sees ctrlKey and the rest.",
        Schema(SelectorProp + "," + IndexProp + "," + PointProps + "," + Prop("dx", "number", "Horizontal notches (default 0).") + "," + Prop("dy", "number", "Vertical notches (default 0).")
            + "," + Prop("modifiers", "string", "Modifier keys held during the turn, joined with +: Ctrl, Shift, Alt, Meta.")), true,
        a =>
        {
            var dx = a.Number("dx") ?? 0;
            var dy = a.Number("dy") ?? 0;
            var mods = ParseModifiers(a.String("modifiers"));
            var (x, y, el) = Target(a, needVisible: false);
            MoveTo(x, y);
            var inj = _host.Platform.Injector;
            foreach (var m in mods)
            {
                inj.Key(W.Window.Id, m, true);
            }

            // The platform's wheel deltas point the way a host's do (positive is up and left); the verb's follow the DOM (positive scrolls down and right).
            inj.Wheel(W.Window.Id, (float)-dx, (float)-dy);
            Settle();
            for (var i = mods.Count - 1; i >= 0; i--)
            {
                inj.Key(W.Window.Id, mods[i], false);
            }

            Settle();
            return PointResult(x, y, el);
        });

    private static List<Key> ParseModifiers(string? chord)
    {
        if (string.IsNullOrWhiteSpace(chord))
        {
            return [];
        }

        // A chord of modifiers alone: reuse the chord parser by naming a placeholder key it then drops.
        var (mods, _) = ParseChord(chord + "+A");
        return mods;
    }

    private Verb Pen => new("pen",
        "Draws with a pen: contact at the element's centre (or x, y) with the given pressure, then a stroke by dx, dy CSS pixels, then lift. The page gets pointer events of type 'pen' with that pressure.",
        Schema(SelectorProp + "," + IndexProp + "," + PointProps + "," + Prop("pressure", "number", "Pressure, 0 to 1 (default 0.5).", ",\"minimum\":0,\"maximum\":1")
            + "," + Prop("dx", "number", "Horizontal stroke in CSS px (default 0).") + "," + Prop("dy", "number", "Vertical stroke in CSS px (default 0).")), true,
        a =>
        {
            var pressure = (float)(a.Number("pressure") ?? 0.5);
            var dx = a.Number("dx") ?? 0;
            var dy = a.Number("dy") ?? 0;
            var (x, y, el) = Target(a, needVisible: false);
            var inj = _host.Platform.Injector;
            var id = W.Window.Id;
            var s = Scale;
            inj.TouchDown(id, 1, (float)(x * s) + OriginX, (float)(y * s) + OriginY, pressure, PointerKind.Pen);
            _host.Step(0);
            if (dx != 0 || dy != 0)
            {
                for (var i = 1; i <= 4; i++)
                {
                    inj.TouchMove(id, 1, (float)((x + (dx * i / 4)) * s) + OriginX, (float)((y + (dy * i / 4)) * s) + OriginY, pressure, PointerKind.Pen);
                    _host.Step(0);
                }
            }

            inj.TouchUp(id, 1, (float)((x + dx) * s) + OriginX, (float)((y + dy) * s) + OriginY);
            Settle();
            return PointResult(x + dx, y + dy, el);
        });

    private Verb Compose => new("compose",
        "Types through an input method: shows 'preedit' in the focused field as uncommitted text (compositionstart/compositionupdate), and with 'commit' true then commits 'text' (or the preedit) as the composition's result (compositionend).",
        Schema(Props(Prop("preedit", "string", "The uncommitted text the input method shows."), Prop("commit", "boolean", "Commit after showing the preedit."), Prop("text", "string", "What to commit (default the preedit)."))), true,
        a =>
        {
            var preedit = a.String("preedit") ?? "";
            var inj = _host.Platform.Injector;
            var id = W.Window.Id;
            if (preedit.Length > 0)
            {
                inj.Composition(id, preedit);
                Settle();
            }

            if (a.Bool("commit") ?? false)
            {
                inj.Composition(id, "");
                inj.Text(id, a.String("text") ?? preedit);
                Settle();
            }

            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteString("value", Page.FocusedElement.IsNull ? "" : Page.GetValue(Page.FocusedElement));
            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb Focus => new("focus",
        "Gives an element keyboard focus the way a script's focus() does (use 'click' to focus the way a person does, or 'press' Tab).",
        Schema(SelectorProp + "," + IndexProp, "\"selector\""), true,
        a =>
        {
            var selector = a.RequiredString("selector");
            var index = a.Int("index", 0, int.MaxValue) ?? 0;
            var el = Find(selector, index, out _);
            Pin(el);
            Snapshot(el);
            Page.Focus(el, FocusReason.Script);
            Settle();
            el = Unpin(el);
            Pin(el);
            if (Page.FocusedElement != el)
            {
                throw new HarnessException("unavailable", $"'{selector}' cannot take focus (not focusable, disabled or not rendered).");
            }

            return PointResult(0, 0, el);
        });

    private Verb TypeText => new("type",
        "Types text into the focused element, as a keyboard layout would produce it. With 'selector' the element is clicked first, as a person would do. 'clear' selects what is there first.",
        Schema(Props(SelectorProp, IndexProp, Prop("text", "string", "The text to type."), Prop("clear", "boolean", "Select all (Ctrl+A) before typing, so the text replaces what was there.")), "\"text\""), true,
        a =>
        {
            var text = a.RequiredString("text");
            var selector = a.String("selector");
            var index = a.Int("index", 0, int.MaxValue) ?? 0;
            var clear = a.Bool("clear") ?? false;
            if (text.Length == 0)
            {
                throw HarnessException.Invalid("'type' needs a non-empty 'text'.");
            }

            if (selector is not null)
            {
                var el = Find(selector, index, out _);
                ScrollIntoViewShown(el);
                if (BoxOf(el) is not { } box)
                {
                    throw new HarnessException("not_visible", $"'{selector}' has no box on the page.");
                }

                MoveTo(box.X + (box.Width / 2), box.Y + (box.Height / 2));
                _host.Platform.Injector.PointerButton(W.Window.Id, MouseButton.Left, true);
                _host.Platform.Injector.PointerButton(W.Window.Id, MouseButton.Left, false);
                Settle();
            }

            var focused = Page.FocusedElement;
            if (focused.IsNull && !W.IsFindOpen)
            {
                // An open find bar takes the typing, with or without a focused field.
                throw new HarnessException("no_focus", "Nothing has keyboard focus. Pass 'selector' to click a field first, or call 'focus'.");
            }

            if (clear)
            {
                PressChord("Ctrl+A");
            }

            if (IsTemporalInput(focused))
            {
                TypeIntoTemporal(text);
            }
            else
            {
                _host.Platform.Injector.Text(W.Window.Id, text);
            }

            Settle();
            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteNumber("typed", text.Length);
            o.Writer.WritePropertyName("focused");
            if (Page.FocusedElement.IsNull)
            {
                o.Writer.WriteNullValue();
            }
            else
            {
                WriteElement(o.Writer, Page.FocusedElement, full: false);
            }

            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    // Date and time inputs take their digits and the letters of AM/PM from key events (as in Chrome, which ignores text inserted without keys), so a
    // person's typing arrives as keys with their characters. Everything else about the text goes through as it was.
    private static bool IsTemporalInput(Node element) =>
        !element.IsNull && element.LocalName == "input"
        && element.GetAttribute("type")?.Trim().ToLowerInvariant() is "date" or "time" or "datetime-local" or "month" or "week";

    private void TypeIntoTemporal(string text)
    {
        var inj = _host.Platform.Injector;
        var id = W.Window.Id;
        foreach (var c in text)
        {
            var key = char.IsAsciiDigit(c) ? KeyByName(c.ToString()) : char.IsAsciiLetter(c) ? KeyByName(c.ToString()) : null;
            if (key is { } k)
            {
                inj.Key(id, k, true);
                inj.Text(id, c.ToString());
                inj.Key(id, k, false);
            }
            else
            {
                inj.Text(id, c.ToString());
            }
        }
    }

    private Verb Press => new("press",
        "Presses a key or a chord, such as Tab, Enter, Escape, ArrowDown, F5, a, Shift+Tab, Ctrl+A, Ctrl+Shift+P. Modifiers: Ctrl, Shift, Alt, Meta. Keys are the physical key names of OnePlatform's Key (case does not matter); a single letter or digit is that key. This sends key events only; use 'type' for text.",
        Schema(Props(Prop("keys", "string", "The chord, joined with +."), Prop("repeat", "integer", "How many times (default 1).", ",\"minimum\":1,\"maximum\":1000")), "\"keys\""), true,
        a =>
        {
            var keys = a.RequiredString("keys");
            var repeat = a.Int("repeat", 1, 1000) ?? 1;
            for (var i = 0; i < repeat; i++)
            {
                PressChord(keys);
            }

            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WritePropertyName("focused");
            if (W.IsClosed)
            {
                o.Writer.WriteNullValue();
                o.Writer.WriteBoolean("windowClosed", true);
            }
            else if (Page.FocusedElement.IsNull)
            {
                o.Writer.WriteNullValue();
            }
            else
            {
                WriteElement(o.Writer, Page.FocusedElement, full: false);
            }

            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private void PressChord(string chord)
    {
        var (mods, key) = ParseChord(chord);
        var inj = _host.Platform.Injector;
        var id = W.Window.Id;
        foreach (var m in mods)
        {
            inj.Key(id, m, true);
        }

        inj.KeyPress(id, key);
        for (var i = mods.Count - 1; i >= 0; i--)
        {
            inj.Key(id, mods[i], false);
        }

        Settle();
    }

    private static (List<Key> Modifiers, Key Key) ParseChord(string chord)
    {
        var parts = chord.Split('+', StringSplitOptions.TrimEntries);
        if (chord.EndsWith("++", StringComparison.Ordinal))
        {
            // "Ctrl++" is Ctrl and the plus key, which is Equal with Shift on a US layout; name it as Shift+Equal instead.
            throw HarnessException.Invalid("Name the plus key as 'Shift+Equal'.");
        }

        var mods = new List<Key>();
        Key? key = null;
        for (var i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (p.Length == 0)
            {
                throw HarnessException.Invalid($"'{chord}' has an empty part; write chords like 'Ctrl+Shift+Tab'.");
            }

            var mod = ModifierKey(p);
            if (mod is { } m && i < parts.Length - 1)
            {
                mods.Add(m);
                continue;
            }

            if (i != parts.Length - 1)
            {
                throw HarnessException.Invalid($"'{p}' in '{chord}' is not a modifier (Ctrl, Shift, Alt, Meta); the key goes last.");
            }

            key = KeyByName(p) ?? throw HarnessException.Invalid($"'{p}' is not a key name. Use names such as Tab, Enter, Escape, ArrowDown, Space, F5, a, 1.");
        }

        return (mods, key ?? throw HarnessException.Invalid($"'{chord}' names no key."));
    }

    private static Key? ModifierKey(string name) => name.ToLowerInvariant() switch
    {
        "ctrl" or "control" => Key.LeftControl,
        "shift" => Key.LeftShift,
        "alt" or "option" => Key.LeftAlt,
        "meta" or "cmd" or "command" or "super" or "win" => Key.LeftMeta,
        _ => null,
    };

    private static Key? KeyByName(string name)
    {
        if (name.Length == 1)
        {
            var c = char.ToUpperInvariant(name[0]);
            if (c is >= 'A' and <= 'Z')
            {
                return (Key)((int)Key.A + (c - 'A'));
            }

            if (c is >= '1' and <= '9')
            {
                return (Key)((int)Key.Digit1 + (c - '1'));
            }

            if (c == '0')
            {
                return Key.Digit0;
            }
        }

        switch (name.ToLowerInvariant())
        {
            case "esc": return Key.Escape;
            case "return": return Key.Enter;
            case "del": return Key.Delete;
            case "up": return Key.ArrowUp;
            case "down": return Key.ArrowDown;
            case "left": return Key.ArrowLeft;
            case "right": return Key.ArrowRight;
            case "pgup": return Key.PageUp;
            case "pgdn": return Key.PageDown;
        }

        if (name.Length > 1 && !char.IsDigit(name[0]) && Enum.TryParse<Key>(name, ignoreCase: true, out var k) && Enum.IsDefined(k) && k != Key.Unknown)
        {
            return k;
        }

        return null;
    }
}
