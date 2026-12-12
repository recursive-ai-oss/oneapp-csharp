using System.Globalization;
using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A control for choosing a number between <see cref="Min"/> and <see cref="Max"/> by dragging a thumb along a track or with the keyboard.
/// </summary>
/// <remarks>
/// The thumb is a <c>role="slider"</c> element with <c>aria-valuemin</c>, <c>aria-valuemax</c>, <c>aria-valuenow</c> and <c>aria-orientation</c>.
/// Left and Down (Right and Up) change the value by <see cref="Step"/>, Page Down and Page Up by ten steps, Home and End go to the ends, as the
/// WAI-ARIA slider pattern asks. Like <see cref="Switch"/> it is controlled when <see cref="OnValueChange"/> is set (the parent decides and a value it accepts
/// comes back through <see cref="Value"/>) and otherwise keeps its own value. Values are rounded to a multiple of <see cref="Step"/> from <see cref="Min"/>. The pointer
/// drags the thumb while a button is held over the control. Attributes the page writes on the tag that are not parameters go to the control's root element. All
/// members are for the UI thread.
/// </remarks>
public partial class Slider
{
    private const double ThumbSize = 12;

    private ElementRef Root { get; } = new();

    /// <summary>The current value.</summary>
    [Param]
    public partial double Value { get; set; }

    /// <summary>The smallest value. Default 0.</summary>
    [Param]
    public partial double Min { get; set; }

    /// <summary>The largest value. Default 100. A value below <see cref="Min"/> is treated as <see cref="Min"/>.</summary>
    [Param]
    public partial double Max { get; set; }

    /// <summary>The amount one arrow key press changes the value by, and the grid the pointer snaps to. Default 1. Zero or less is treated as 1.</summary>
    [Param]
    public partial double Step { get; set; }

    /// <summary>Whether the slider is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The accessible name; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The element id of the thumb, so a <see cref="Label"/> can name the slider; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>Called with the new value after the person moves the thumb. Not called while <see cref="Disabled"/> or when the value did not change.</summary>
    [Param]
    public partial Action<double>? OnValueChange { get; set; }

    [State]
    private partial bool Dragging { get; set; }

    /// <summary>Creates a slider from 0 to 100 in steps of 1, at 0.</summary>
    public Slider()
    {
        Max = 100;
        Step = 1;
    }

    private double EffectiveMax => Max < Min ? Min : Max;

    private double Percent
    {
        get
        {
            double span = EffectiveMax - Min;
            return span <= 0 ? 0 : Math.Clamp((Value - Min) / span * 100, 0, 100);
        }
    }

    private string RangeWidth => Pct(Percent);

    // The thumb stays inside the track: its left edge runs from 0 to (width - thumb), so it sits at p% of the free width.
    private string ThumbLeft => "calc(" + Pct(Percent) + " - " + (Percent * ThumbSize / 100).ToString("0.###", CultureInfo.InvariantCulture) + "px)";

    private string Now => Value.ToString("0.###", CultureInfo.InvariantCulture);

    private string MinText => Min.ToString("0.###", CultureInfo.InvariantCulture);

    private string MaxText => EffectiveMax.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Pct(double p) => p.ToString("0.####", CultureInfo.InvariantCulture) + "%";

    private double Snap(double v)
    {
        double step = Step > 0 ? Step : 1;
        double snapped = Min + (Math.Round((v - Min) / step) * step);
        // Keep the top end reachable when the range is not a whole number of steps.
        if (v >= EffectiveMax - (step / 2) && snapped > EffectiveMax)
        {
            snapped = EffectiveMax;
        }

        return Math.Clamp(Math.Round(snapped, 10), Min, EffectiveMax);
    }

    private void Set(double v)
    {
        double next = Snap(v);
        if (next == Value || Disabled)
        {
            return;
        }

        if (OnValueChange is { } changed)
        {
            changed(next);
            return;
        }

        Value = next;
    }

    private void FromPointer(MouseEvent e)
    {
        if (!Root.IsBound || Root.GetBoundingClientRect() is not { } box || box.Width <= ThumbSize)
        {
            return;
        }

        double fraction = Math.Clamp((e.ClientX - box.X - (ThumbSize / 2)) / (box.Width - ThumbSize), 0, 1);
        Set(Min + (fraction * (EffectiveMax - Min)));
    }

    private void Down(PointerEvent e)
    {
        if (Disabled || e.Button != 0)
        {
            return;
        }

        Dragging = true;
        FromPointer(e);
    }

    private void Move(PointerEvent e)
    {
        if (Dragging && (e.Buttons & 1) != 0)
        {
            FromPointer(e);
        }
        else if (Dragging)
        {
            Dragging = false;
        }
    }

    private void Up() => Dragging = false;

    private void Key(KeyboardEvent e)
    {
        if (Disabled)
        {
            return;
        }

        double step = Step > 0 ? Step : 1;
        double? next = e.Key switch
        {
            "ArrowRight" or "ArrowUp" => Value + step,
            "ArrowLeft" or "ArrowDown" => Value - step,
            "PageUp" => Value + (10 * step),
            "PageDown" => Value - (10 * step),
            "Home" => Min,
            "End" => EffectiveMax,
            _ => null,
        };
        if (next is { } v)
        {
            e.PreventDefault();
            Set(v);
        }
    }
}
