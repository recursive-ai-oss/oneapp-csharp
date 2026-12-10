using OneApp.Rendering;
using RecursiveAI.OneHtml;
using OneRender.Interaction;

namespace OneApp.Accessibility;

/// <summary>
/// What an assistive technology's requests do to a page, always as the page's own input. Shared by the AT-SPI bridge and the macOS provider so
/// both behave alike; <c>changed</c> is called when the page may have changed, so the caller looks at it again.
/// </summary>
internal static class PageActions
{
    // The element in the page's current snapshot. A press, a typed value or a selection edits the page, which then takes a new snapshot, so the node
    // the accessibility tree kept from before is out of date for the next request; its editable-document handle is not.
    private static Node Current(AtspiNode n, InteractivePage page) =>
        ReferenceEquals(n.Dom.Document, page.Page.Document) || n.Source.IsNull ? n.Dom : page.NodeOf(n.Source);

    /// <summary>Moves keyboard focus to an element, the way a script's <c>focus()</c> does.</summary>
    public static bool GrabFocus(AtspiNode n, Action changed)
    {
        if (n.OnFocus is { } focus)
        {
            var done = focus();
            changed();
            return done;
        }

        if (n.Window is not { IsClosed: false } w || n.Dom.IsNull || w.Page is null)
        {
            return false;
        }

        var ok = w.Screen.FocusNode(Current(n, w.Page));
        w.Invalidate();
        changed();
        return ok;
    }

    /// <summary>
    /// Presses an element like a person: moves the pointer onto its centre, presses and releases the primary button, so hover, active and focus
    /// states, the page's own listeners and its default actions all run. An element that is off screen or covered cannot be pressed that way and
    /// gets the DOM's <c>click()</c> instead, which is what a browser gives assistive technology for the same case.
    /// </summary>
    public static bool Press(AtspiNode n, Action changed)
    {
        if (n.OnPress is { } press)
        {
            var done = press();
            changed();
            return done;
        }

        if (n.Window is not { IsClosed: false } w || n.Dom.IsNull || w.Page is not { } page)
        {
            return false;
        }

        var dom = Current(n, page);
        var scale = w.Screen.Size.Scale;
        var r = page.Layout.GetBoundingClientRect(dom);
        var cx = r.X + r.Width / 2;
        var cy = r.Y + r.Height / 2;
        var vw = w.Screen.Viewport;
        var hit = r.Width > 0 && r.Height > 0 && cx >= 0 && cy >= 0 && cx < vw.Width && cy < vw.Height ? page.ElementFromPoint(cx, cy) : default;
        if (!hit.IsNull && (hit == dom || dom.Contains(hit)))
        {
            var (px, py) = ((float)(cx * scale), (float)(cy * scale));
            w.Screen.Pointer(OneRender.Interaction.PointerAction.Move, px, py, 0);
            w.Screen.Pointer(OneRender.Interaction.PointerAction.Down, px, py, 0);
            w.Screen.Pointer(OneRender.Interaction.PointerAction.Up, px, py, 0);
        }
        else
        {
            w.Screen.ClickNode(dom);
        }

        w.Invalidate();
        changed();
        return true;
    }

    /// <summary>Sets the text of a field the way typing does: focus it, select everything, and type the new text (or press Backspace for none).</summary>
    public static bool ReplaceText(AtspiNode n, string text, int caret, Action changed)
    {
        if (n.OnSetText is { } set)
        {
            var done = set(text);
            changed();
            return done;
        }

        if (n.Window is not { IsClosed: false } w || n.Dom.IsNull || w.Page is not { } page || !n.IsTextControl)
        {
            return false;
        }

        var screen = w.Screen;
        var dom = Current(n, page);
        if (page.FocusedElement != dom && !screen.FocusNode(dom))
        {
            return false;
        }

        screen.SelectAll();
        if (text.Length == 0)
        {
            screen.Key("Backspace", "Backspace", true, OneRender.Interaction.KeyModifiers.None);
            screen.Key("Backspace", "Backspace", false, OneRender.Interaction.KeyModifiers.None);
        }
        else
        {
            screen.Text(text);
        }

        if (caret >= 0)
        {
            screen.SetSelection(dom, caret, caret);
        }

        w.Invalidate();
        changed();
        return true;
    }

    /// <summary>
    /// Replaces a range of an editing host's text the way typing does: selects it, then types the new text (Enter for each line break) or presses
    /// Backspace for none, so the page's own input handling decides what happens to its markup. A caret of -1 leaves the caret where the edit puts it.
    /// </summary>
    public static bool EditRange(AtspiNode n, int start, int end, string text, int caret, Action changed)
    {
        if (n.Window is not { IsClosed: false } w || n.Dom.IsNull || w.Page is not { } page || !n.IsEditingHost || start < 0 || end < start || end > n.Text.Length)
        {
            return false;
        }

        var screen = w.Screen;
        var dom = Current(n, page);
        if (page.FocusedElement != dom && !screen.FocusNode(dom))
        {
            return false;
        }

        if (!SelectInHost(page, dom, start, end))
        {
            return false;
        }

        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (text.Length == 0)
        {
            if (end > start)
            {
                Tap(screen, "Backspace");
            }
        }
        else
        {
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    Tap(screen, "Enter");
                }

                if (lines[i].Length > 0)
                {
                    screen.Text(lines[i]);
                }
            }
        }

        if (caret >= 0)
        {
            SelectInHost(page, Current(n, page), caret, caret);
        }

        w.Invalidate();
        changed();
        return true;
    }

    private static void Tap(PageScreen screen, string key)
    {
        screen.Key(key, key, true, OneRender.Interaction.KeyModifiers.None);
        screen.Key(key, key, false, OneRender.Interaction.KeyModifiers.None);
    }

    private static bool SelectInHost(InteractivePage page, Node host, int start, int end)
    {
        var text = EditableHost.Read(host);
        if (start > text.Text.Length || end > text.Text.Length)
        {
            return false;
        }

        var (a, ao) = text.PointAt(start);
        var (f, fo) = text.PointAt(end);
        return page.SetBaseAndExtent(a, ao, f, fo);
    }

    /// <summary>
    /// The clipboard calls of the EditableText interface: copy a range, cut it, or paste the clipboard's text at a position. Text goes through the
    /// window's own clipboard, and a password field gives nothing away.
    /// </summary>
    public static bool Clipboard(AtspiNode n, string action, int start, int end, int pos, Action changed)
    {
        if (n.Window is not { IsClosed: false } w || w.Screen.Clipboard is not { } clip || (n.Role == Atspi.PasswordText && action != "PasteText"))
        {
            return false;
        }

        if (action == "PasteText")
        {
            var text = clip.GetText();
            return !string.IsNullOrEmpty(text) && Edit(n, pos, pos, text, pos + text.Length, changed);
        }

        if (start < 0 || end < start || end > n.Text.Length)
        {
            return false;
        }

        clip.SetText(n.Text[start..end]);
        return action == "CopyText" || Edit(n, start, end, "", start, changed);
    }

    /// <summary>Replaces a range of a text field or editing host with text, leaving the caret at <paramref name="caret"/>.</summary>
    public static bool Edit(AtspiNode n, int start, int end, string text, int caret, Action changed)
    {
        if (n.IsEditingHost)
        {
            return EditRange(n, start, end, text, caret, changed);
        }

        if (start < 0 || end < start || end > n.Text.Length)
        {
            return false;
        }

        return ReplaceText(n, n.Text[..start] + text + n.Text[end..], caret, changed);
    }

    public static bool SetSelection(AtspiNode n, int start, int end, Action changed)
    {
        if (n.IsEditingHost && n.Window is { IsClosed: false } hw && hw.Page is { } hp && start >= 0 && end >= 0 && start <= n.Text.Length && end <= n.Text.Length)
        {
            var selected = SelectInHost(hp, Current(n, hp), start, end);
            hw.Invalidate();
            changed();
            return selected;
        }

        if (n.Window is not { IsClosed: false } w || n.Dom.IsNull || !n.IsTextControl || start < 0 || end < 0 || start > n.Text.Length || end > n.Text.Length)
        {
            return false;
        }

        var ok = w.Page is { } own && w.Screen.SetSelection(Current(n, own), start, end);
        w.Invalidate();
        changed();
        return ok;
    }

    /// <summary>
    /// Steps a slider or spin button by one, the way its arrow keys do: focuses it and presses the key, so the page's own handling decides what
    /// a step means.
    /// </summary>
    public static bool Step(AtspiNode n, bool up, Action changed)
    {
        if (n.Window is not { IsClosed: false } w || n.Dom.IsNull || w.Page is not { } page)
        {
            return false;
        }

        var screen = w.Screen;
        var dom = Current(n, page);
        if (page.FocusedElement != dom && !screen.FocusNode(dom))
        {
            return false;
        }

        var key = up ? "ArrowUp" : "ArrowDown";
        screen.Key(key, key, true, OneRender.Interaction.KeyModifiers.None);
        screen.Key(key, key, false, OneRender.Interaction.KeyModifiers.None);
        w.Invalidate();
        changed();
        return true;
    }
}
