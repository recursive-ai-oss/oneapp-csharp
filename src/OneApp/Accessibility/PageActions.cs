namespace OneApp.Accessibility;

/// <summary>
/// What an assistive technology's requests do to a page, always as the page's own input. Shared by the AT-SPI bridge and the macOS provider so
/// both behave alike; <c>changed</c> is called when the page may have changed, so the caller looks at it again.
/// </summary>
internal static class PageActions
{
    /// <summary>Moves keyboard focus to an element, the way a script's <c>focus()</c> does.</summary>
    public static bool GrabFocus(AtspiNode n, Action changed)
    {
        if (n.Window is not { IsClosed: false } w || n.Dom.IsNull || w.Page is null)
        {
            return false;
        }

        var ok = w.Screen.FocusNode(n.Dom);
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
        if (n.Window is not { IsClosed: false } w || n.Dom.IsNull || w.Page is not { } page)
        {
            return false;
        }

        var scale = w.Screen.Size.Scale;
        var r = page.Layout.GetBoundingClientRect(n.Dom);
        var cx = r.X + r.Width / 2;
        var cy = r.Y + r.Height / 2;
        var vw = w.Screen.Viewport;
        var hit = r.Width > 0 && r.Height > 0 && cx >= 0 && cy >= 0 && cx < vw.Width && cy < vw.Height ? page.ElementFromPoint(cx, cy) : default;
        if (!hit.IsNull && (hit == n.Dom || n.Dom.Contains(hit)))
        {
            var (px, py) = ((float)(cx * scale), (float)(cy * scale));
            w.Screen.Pointer(OneRender.Interaction.PointerAction.Move, px, py, 0);
            w.Screen.Pointer(OneRender.Interaction.PointerAction.Down, px, py, 0);
            w.Screen.Pointer(OneRender.Interaction.PointerAction.Up, px, py, 0);
        }
        else
        {
            w.Screen.ClickNode(n.Dom);
        }

        w.Invalidate();
        changed();
        return true;
    }

    /// <summary>Sets the text of a field the way typing does: focus it, select everything, and type the new text (or press Backspace for none).</summary>
    public static bool ReplaceText(AtspiNode n, string text, int caret, Action changed)
    {
        if (n.Window is not { IsClosed: false } w || n.Dom.IsNull || w.Page is not { } page || !n.IsTextControl)
        {
            return false;
        }

        var screen = w.Screen;
        if (page.FocusedElement != n.Dom && !screen.FocusNode(n.Dom))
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
            screen.SetSelection(n.Dom, caret, caret);
        }

        w.Invalidate();
        changed();
        return true;
    }

    public static bool SetSelection(AtspiNode n, int start, int end, Action changed)
    {
        if (n.Window is not { IsClosed: false } w || n.Dom.IsNull || !n.IsTextControl || start < 0 || end < 0 || start > n.Text.Length || end > n.Text.Length)
        {
            return false;
        }

        var ok = w.Screen.SetSelection(n.Dom, start, end);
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
        if (page.FocusedElement != n.Dom && !screen.FocusNode(n.Dom))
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
