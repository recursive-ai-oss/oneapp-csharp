namespace OneApp.Rendering;

// Find in page: the engine searches and paints the highlights; the screen repaints after each call, since the highlights are part of the paint.
internal sealed partial class PageScreen
{
    /// <summary>The find bar drawn over this page, a page of its own in window pixels; null when none is open.</summary>
    internal PageScreen? Bar { get; set; }

    private bool _findShown;

    /// <summary>The 0-based index of the active match, or -1.</summary>
    internal int FindActiveIndex => Interactive?.FindActiveIndex ?? -1;

    /// <summary>Searches for the text, highlights every match and scrolls to the first at or below the top of the window. Returns how many matched.</summary>
    internal int Find(string query)
    {
        if (Interactive is not { } page)
        {
            return 0;
        }

        var count = page.FindText(query);
        _findShown = count > 0;
        Shown();
        return count;
    }

    /// <summary>Moves the active match; false when nothing matched.</summary>
    internal bool FindNext(bool forward)
    {
        if (Interactive is not { } page)
        {
            return false;
        }

        var moved = page.FindNext(forward);
        Shown();
        return moved;
    }

    /// <summary>Removes the highlights.</summary>
    internal void ClearFind()
    {
        if (Interactive is { } page)
        {
            page.ClearFind();
            _findShown = false;
            Shown();
        }
    }

    // The search moved the selection and may have scrolled: paint it all again.
    private void Shown()
    {
        _selectionDirty = true;
        Apply(OneRender.Interaction.InputOutcome.Relaid | OneRender.Interaction.InputOutcome.Scrolled);
    }
}
