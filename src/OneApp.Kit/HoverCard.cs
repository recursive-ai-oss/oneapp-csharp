using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A card of preview content that appears when the pointer rests on a link or when it has keyboard focus. The <c>trigger</c> slot holds the element it is
/// attached to (usually a link or a <see cref="Button"/>); the default slot holds the card's content.
/// </summary>
/// <remarks>
/// The card opens after <see cref="OpenDelay"/> of hovering, or at once when the trigger takes keyboard focus, and closes <see cref="CloseDelay"/> after the pointer
/// leaves both the trigger and the card (so the pointer can cross the small gap), after Escape, or when focus leaves. It is supplementary: it never takes focus and the
/// information must also be reachable some other way (WAI-ARIA authoring practices, tooltip and disclosure guidance). Give the card an <see cref="Id"/> and the trigger
/// <c>aria-describedby</c> with the same value to link them. Timers need the host's scheduler (the native host and the browser bridge provide it). All members are for the UI thread.
/// </remarks>
public partial class HoverCard
{
    private IDisposable? _timer;

    /// <summary>Whether the card is forced open. Leave false to let hover and focus decide.</summary>
    [Param]
    public partial bool Open { get; set; }

    /// <summary>The element id of the card, for the trigger's <c>aria-describedby</c>; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The side of the trigger the card appears on. Default <see cref="OverlaySide.Bottom"/>.</summary>
    [Param]
    public partial OverlaySide Side { get; set; }

    /// <summary>How the card lines up with the trigger. Default <see cref="OverlayAlign.Center"/>.</summary>
    [Param]
    public partial OverlayAlign Align { get; set; }

    /// <summary>The gap between trigger and card in CSS pixels. Default 4.</summary>
    [Param]
    public partial int SideOffset { get; set; }

    /// <summary>The card's width as a CSS length. Default <c>16rem</c>.</summary>
    [Param]
    public partial string Width { get; set; }

    /// <summary>Milliseconds the pointer rests on the trigger before the card opens. Default 700.</summary>
    [Param]
    public partial int OpenDelay { get; set; }

    /// <summary>Milliseconds after the pointer leaves before the card closes. Default 300.</summary>
    [Param]
    public partial int CloseDelay { get; set; }

    [State]
    private partial bool Shown { get; set; }

    private ElementRef Wrapper { get; } = new();

    private bool Hovered { get; set; }

    private bool Focused { get; set; }

    /// <summary>Creates a hover card that opens below its trigger.</summary>
    public HoverCard()
    {
        Align = OverlayAlign.Center;
        SideOffset = 4;
        Width = "16rem";
        OpenDelay = 700;
        CloseDelay = 300;
    }

    private bool Visible => Open || Shown;

    private void Entered()
    {
        Hovered = true;
        Schedule(OpenDelay);
    }

    private void Left()
    {
        Hovered = false;
        Schedule(CloseDelay);
    }

    private void FocusedIn()
    {
        Focused = true;
        Shown = true;
        CancelTimer();
    }

    private void FocusedOut()
    {
        Focused = false;
        Schedule(0);
    }

    private void Keys(KeyboardEvent e)
    {
        if (e.Key == "Escape" && Shown)
        {
            Hovered = false;
            Focused = false;
            CancelTimer();
            Shown = false;
        }
    }

    // Applies the hover and focus state after a delay: the card is wanted while either holds.
    private void Schedule(int delayMs)
    {
        CancelTimer();
        void Apply()
        {
            _timer = null;
            Shown = Hovered || Focused;
        }

        if (delayMs > 0)
        {
            TimeSpan delay = TimeSpan.FromMilliseconds(delayMs);
            _timer = Context.HasScheduler ? SetTimeout(delay, Apply) : KitTimers.After(delay, Apply);
            if (_timer is not null)
            {
                return;
            }
        }

        Apply();
    }

    private void CancelTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }

    /// <inheritdoc />
    protected override void OnDisposed() => CancelTimer();
}
