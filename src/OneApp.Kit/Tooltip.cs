using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A short hint that appears beside the element in its content when the pointer rests on it or it gets keyboard focus, and goes away on Escape,
/// when the pointer leaves or when focus leaves. The default slot holds the element the hint is about.
/// </summary>
/// <remarks>
/// The hint is <c>role="tooltip"</c>. Give the element inside <c>AriaDescribedBy</c> set to <see cref="Id"/> so assistive technology reads it; the kit
/// cannot set that on an element it does not own. A positive <see cref="DelayMs"/> runs on the host's scheduler (<see cref="UiContext.Scheduler"/>, set by the app host and the browser
/// bridge, or <see cref="KitTimers"/> as a fallback); without either the hint appears at once. All members are for the UI thread.
/// </remarks>
public partial class Tooltip
{
    private IDisposable? _timer;

    /// <summary>The hint's text.</summary>
    [Param]
    public partial string Text { get; set; }

    /// <summary>The hint's element id, for the described element's <c>aria-describedby</c>; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The side of the element the hint appears on. Default <see cref="OverlaySide.Top"/>.</summary>
    [Param]
    public partial OverlaySide Side { get; set; }

    /// <summary>How the hint lines up with the element. Default <see cref="OverlayAlign.Center"/>.</summary>
    [Param]
    public partial OverlayAlign Align { get; set; }

    /// <summary>How long the pointer must rest before the hint appears, in milliseconds. Default 0 (focus shows it at once either way).</summary>
    [Param]
    public partial int DelayMs { get; set; }

    /// <summary>Whether the hint is held open whatever the pointer and focus do, for a hint that is shown from code. Default false.</summary>
    [Param]
    public partial bool Open { get; set; }

    /// <summary>Whether the tooltip is switched off: it never shows, though the wrapped element is still there. Default false.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    [State]
    private partial bool Shown { get; set; }

    [State]
    private partial bool Dismissed { get; set; }

    [State]
    private partial OverlaySide? PlacedSide { get; set; }

    private ElementRef Wrapper { get; } = new();

    private OverlaySide ArrowSide => PlacedSide ?? Side;

    private void Placed(OverlaySide side) => PlacedSide = side;

    private bool Hovered { get; set; }

    private bool Focused { get; set; }

    /// <summary>Creates a tooltip above its element.</summary>
    public Tooltip()
    {
        Text = "";
        Side = OverlaySide.Top;
        Align = OverlayAlign.Center;
    }

    private bool Visible => !Disabled && (Open || (Shown && !Dismissed));

    private void Entered()
    {
        Hovered = true;
        _timer?.Dispose();
        _timer = null;
        if (DelayMs > 0)
        {
            void Show()
            {
                _timer = null;
                Refresh();
            }

            _timer = Context.HasScheduler ? SetTimeout(TimeSpan.FromMilliseconds(DelayMs), Show) : KitTimers.After(TimeSpan.FromMilliseconds(DelayMs), Show);
            if (_timer is not null)
            {
                return;
            }
        }

        Refresh();
    }

    private void Left()
    {
        Hovered = false;
        _timer?.Dispose();
        _timer = null;
        Dismissed = false;
        Refresh();
    }

    private void FocusedIn()
    {
        Focused = true;
        Refresh();
    }

    private void FocusedOut()
    {
        Focused = false;
        Dismissed = false;
        Refresh();
    }

    private void Refresh() => Shown = Hovered || Focused;

    private void Keys(KeyboardEvent e)
    {
        // Escape hides the hint without taking the focus away; it stays hidden until the pointer or focus leaves and comes back.
        if (e.Key == "Escape" && Shown && !Dismissed)
        {
            Dismissed = true;
        }
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
