using OneRender.Interaction;

namespace OneApp.Rendering;

// What the page asks of its window to check spelling; the window brings the checkers.
internal sealed partial class PageScreen
{
    private ISpellingHost? _spellingHost;

    /// <summary>The host that answers the page's spelling requests; null leaves fields unchecked. Applied to each page this screen creates.</summary>
    internal ISpellingHost? SpellingHost
    {
        get => _spellingHost;
        set
        {
            _spellingHost = value;
            if (Interactive is { } p)
            {
                p.SpellingHost = value;
            }
        }
    }

    /// <summary>The marked word under a point in CSS pixels, or null.</summary>
    internal Misspelling? MisspellingAt(double cx, double cy) => Interactive is { } p && p.TryGetMisspellingAt(cx, cy, out var m) ? m : null;

    /// <summary>
    /// The marked word a keyboard-opened menu belongs to: the one the caret is in or touches, found by probing the line the caret is on. Null when none.
    /// </summary>
    internal Misspelling? MisspellingAtCaret()
    {
        if (Interactive is not { } p || p.FocusedElement.IsNull || !p.TryGetCaretRect(out var caret))
        {
            return null;
        }

        var y = caret.Y + (caret.Height / 2);
        foreach (var dx in new[] { -1.0, 1.0, -3.0, 3.0 })
        {
            if (p.TryGetMisspellingAt(caret.X + dx, y, out var m))
            {
                return m;
            }
        }

        return null;
    }

    /// <summary>Selects a marked word in its text field, as a right click on it does in a browser. Editing hosts keep the caret the click placed.</summary>
    internal void SelectMisspelling(Misspelling m, double cx, double cy)
    {
        if (Interactive is not { } p || !p.TextControlCaretFromPoint(cx, cy, out var control, out var offset) || !control.Equals(m.Element))
        {
            return;
        }

        var value = p.GetValue(control);
        for (var at = value.IndexOf(m.Word, StringComparison.Ordinal); at >= 0; at = value.IndexOf(m.Word, at + 1, StringComparison.Ordinal))
        {
            if (offset >= at && offset <= at + m.Word.Length)
            {
                Apply(p.SetSelection(control, at, at + m.Word.Length));
                return;
            }
        }
    }
}
