using OneUI.Components;

namespace OneApp.Kit;

/// <summary>Where a <see cref="SelectBox"/>'s list opens.</summary>
public enum SelectPosition
{
    /// <summary>Over the trigger, with the chosen option on top of the trigger's text (a list too tall to fit falls back to <see cref="Below"/>).</summary>
    ItemAligned,

    /// <summary>Below the trigger.</summary>
    Below,
}

/// <summary>
/// A control that shows the chosen option and opens a list to choose another. The default slot holds <see cref="SelectItem"/>s, optionally in
/// <see cref="SelectGroup"/>s with <see cref="SelectLabel"/>s and <see cref="SelectSeparator"/>s.
/// </summary>
/// <remarks>
/// Follows the WAI-ARIA select-only combobox pattern: the trigger is <c>role="combobox"</c> and keeps keyboard focus; the list is <c>role="listbox"</c> and the
/// current option is named by <c>aria-activedescendant</c>. Down Arrow, Up Arrow, Enter and Space open the list on the chosen option; inside, Up and Down Arrow, Home
/// and End move the current option, a letter jumps to the next option that starts with it, Enter or Space chooses it, Tab chooses it and moves on, and Escape closes.
/// A click outside closes the list. All members are for the UI thread.
/// </remarks>
public partial class SelectBox
{
    private Action? _changed;
    private SelectModel? _subscribed;

    /// <summary>The chosen value and open state. Required.</summary>
    [Param(Required = true)]
    public partial SelectModel Model { get; set; }

    /// <summary>The text shown while nothing is chosen.</summary>
    [Param]
    public partial string Placeholder { get; set; }

    /// <summary>The list's element id, for <c>aria-controls</c>. Defaults to a generated id.</summary>
    [Param]
    public partial string Id { get; set; }

    /// <summary>The accessible name of the control; null for none (a <see cref="Label"/> can name it with <see cref="TriggerId"/>).</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The element id of the trigger, so a <see cref="Label"/> can name it; null for none.</summary>
    [Param]
    public partial string? TriggerId { get; set; }

    /// <summary>The trigger's width as a CSS length; null sizes it to its content.</summary>
    [Param]
    public partial string? Width { get; set; }

    /// <summary>Whether the control is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether the value is wrong: draws the destructive border and sets <c>aria-invalid</c>.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>The size of the trigger.</summary>
    [Param]
    public partial ControlSize Size { get; set; }

    /// <summary>Where the list opens.</summary>
    [Param]
    public partial SelectPosition Position { get; set; }

    /// <summary>Counts model changes, so the component re-reads the model.</summary>
    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a select with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public SelectBox()
    {
        Model = new SelectModel();
        Placeholder = "";
        Id = OverlayIds.Next("kit-selectbox");
    }

    private bool Open => Model.Open;

    private bool HasValue => Model.SelectedText is not null && Model.Value is { Length: > 0 };

    private string ShownText => Model.SelectedText ?? Placeholder;

    private string? ActiveId => Model.Open ? Model.Active?.OptionId : null;

    private bool Aligned => Position == SelectPosition.ItemAligned && Model.Metrics().Total <= 384;

    // Puts the chosen option's row over the trigger's text: the trigger is 32 px (or 28) high and a row 28.
    private string LayerTop => PlacedTop ?? (Aligned ? AlignedTop : "calc(100% + 4px)");

    private ElementRef Wrapper { get; } = new();

    private ElementRef Layer { get; } = new();

    /// <summary>Where the layer was moved to because the first choice would leave the window; null for the first choice.</summary>
    [State]
    private partial string? PlacedTop { get; set; }

    private bool _wasOpen;

    // Once the list is showing it is measured. The aligned list slides up or down until it is inside the window; a list that opens
    // below the trigger flips above it when that has more room (the same rule as the other overlays).
    private void PlaceLayer()
    {
        if (!Model.Open || !Context.HasQueries || !Layer.IsBound || !Wrapper.IsBound)
        {
            return;
        }

        if (Layer.GetBoundingClientRect() is not { } layer || Wrapper.GetBoundingClientRect() is not { } trigger)
        {
            return;
        }

        DomSize view = Context.GetViewportSize();
        const double Margin = 5;
        double top;
        if (Aligned)
        {
            double shift = 0;
            if (layer.Bottom > view.Height - Margin)
            {
                shift = -Math.Min(layer.Bottom - (view.Height - Margin), layer.Y - Margin);
            }

            if (layer.Y + shift < Margin)
            {
                shift = Margin - layer.Y;
            }

            if (Math.Abs(shift) < 0.5)
            {
                return;
            }

            top = double.Parse(AlignedTop.AsSpan(0, AlignedTop.Length - 2), System.Globalization.CultureInfo.InvariantCulture) + shift;
        }
        else
        {
            PlacedOverlay at = Placement.Resolve(
                new OverlayRect(trigger.X, trigger.Y, trigger.Width, trigger.Height), layer.Width, layer.Height, new OverlayRect(0, 0, view.Width, view.Height), OverlaySide.Bottom, OverlayAlign.Start, 4, Margin);
            if (at.Side == OverlaySide.Bottom)
            {
                return;
            }

            top = -(layer.Height + 4);
        }

        PlacedTop = top.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "px";
    }

    private string AlignedTop
    {
        get
        {
            int trigger = Size == ControlSize.Sm ? 28 : 32;
            int top = ((trigger - SelectModel.ItemHeight) / 2) - Model.Metrics().Offset;
            return top.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
        }
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _changed = () =>
        {
            if (Model.Open && !_wasOpen)
            {
                Context.AfterCommit(PlaceLayer);
            }
            else if (!Model.Open)
            {
                PlacedTop = null;
            }

            Revision++;

            _wasOpen = Model.Open;
        };
        _subscribed.Changed += _changed;
        // The options register as they mount, after this component was built: show the chosen option's text now.
        Revision++;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _changed;
        }
    }

    private void TriggerClicked()
    {
        if (!Disabled)
        {
            Model.Open = !Model.Open;
        }
    }

    private void Dismiss() => Model.Open = false;

    // A click on an option must not take focus away from the trigger, which keeps it throughout.
    private static void KeepFocus(MouseEvent e) => e.PreventDefault();

    private void Keys(KeyboardEvent e)
    {
        if (Disabled)
        {
            return;
        }

        if (!Model.Open)
        {
            if (e.Key is "ArrowDown" or "ArrowUp" or "Enter" or " " or "Home" or "End")
            {
                e.PreventDefault();
                Model.Open = true;
                if (e.Key is "Home" or "End")
                {
                    Model.Navigate(e.Key);
                }
            }
            else if ((e.Modifiers & (EventModifiers.Control | EventModifiers.Alt | EventModifiers.Meta)) == 0 && e.Key.Length == 1 && !char.IsControl(e.Key[0]) && e.Key != " ")
            {
                // Typing on the closed control chooses the matching option, as the pattern describes.
                Model.Open = true;
                Model.Typeahead(e.Key);
                if (Model.Active is { } hit)
                {
                    Model.Choose(hit);
                }
                else
                {
                    Model.Open = false;
                }

                e.PreventDefault();
            }

            return;
        }

        switch (e.Key)
        {
            case "Escape":
                e.PreventDefault();
                Model.Open = false;
                break;
            case "Enter" or " ":
                e.PreventDefault();
                if (Model.Active is { } item)
                {
                    Model.Choose(item);
                }

                break;
            case "Tab":
                if (Model.Active is { } tabbed)
                {
                    Model.Choose(tabbed);
                }
                else
                {
                    Model.Open = false;
                }

                break;
            default:
                if (Model.Navigate(e.Key) || ((e.Modifiers & (EventModifiers.Control | EventModifiers.Alt | EventModifiers.Meta)) == 0 && Model.Typeahead(e.Key)))
                {
                    e.PreventDefault();
                }

                break;
        }
    }
}
