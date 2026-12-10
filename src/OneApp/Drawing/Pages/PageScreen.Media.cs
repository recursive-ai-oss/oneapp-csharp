using OneRender.Interaction;

namespace OneApp.Rendering;

// Video and audio elements: the host plays them, and the page repaints when an element's picture or controls changed.
internal sealed partial class PageScreen
{
    private bool _mediaPending;

    private void WatchMedia(InteractivePage page)
    {
        page.MediaHost = _options.Media;
        page.MediaPaintNeeded += _ =>
        {
            _mediaPending = true;
            _changed = true;
        };
    }

    // The engine marks a media element's box dirty; the repaint is a page repaint, whose list diff leaves damage only in that box.
    private void TakeMediaPaint()
    {
        if (_mediaPending && Interactive is { NeedsMediaPaint: true } && Draw is not null)
        {
            _mediaPending = false;
            Apply(InputOutcome.Relaid);
        }
    }
}
