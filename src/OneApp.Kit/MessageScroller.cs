using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The scrolling area of a conversation. It keeps the newest message in view while output streams in, leaves the reader where they are once they scroll up, and shows a
/// "scroll to latest" button until they are back at the end. Put the messages inside it and call <see cref="ContentChanged"/> after adding or growing one.
/// </summary>
/// <remarks>
/// Give the scroller a height (a fixed one, or a flex child that can shrink). The viewport takes the keyboard focus order's place for the log: it has <c>role="log"</c> and
/// <c>tabindex="0"</c> so the arrow keys scroll it. Scrolling needs the host's layout queries; without them <see cref="ScrollToEnd"/> does nothing. All members are for the UI thread.
/// </remarks>
public partial class MessageScroller
{
    /// <summary>Whether new content keeps the view at the end while the reader is at the end. Default true.</summary>
    [Param]
    public partial bool FollowOutput { get; set; }

    /// <summary>The accessible name of the scroll-to-latest button. Default "Scroll to latest".</summary>
    [Param]
    public partial string ButtonLabel { get; set; }

    /// <summary>The accessible name of the log. Default "Conversation".</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    private ElementRef Viewport { get; } = new();

    [State]
    private partial bool AtEnd { get; set; }

    /// <summary>Creates a scroller that follows output.</summary>
    public MessageScroller()
    {
        FollowOutput = true;
        ButtonLabel = "Scroll to latest";
        AriaLabel = "Conversation";
        AtEnd = true;
    }

    /// <summary>Scrolls to the newest content and resumes following output. Call it from the UI thread.</summary>
    public void ScrollToEnd()
    {
        if (Viewport.IsBound && Context.HasQueries && Viewport.GetScrollMetrics() is { } m)
        {
            Viewport.ScrollTop = m.ScrollHeight;
        }

        AtEnd = true;
    }

    /// <summary>Tells the scroller its content grew or changed. When <see cref="FollowOutput"/> is on and the reader is at the end, it scrolls to the new end.</summary>
    public void ContentChanged()
    {
        if (FollowOutput && AtEnd)
        {
            ScrollToEnd();
        }
    }

    private void Scrolled()
    {
        if (Viewport.IsBound && Context.HasQueries && Viewport.GetScrollMetrics() is { } m)
        {
            AtEnd = m.ScrollTop + m.ClientHeight >= m.ScrollHeight - 8;
        }
    }
}
