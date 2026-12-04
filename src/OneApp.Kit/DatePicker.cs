using System.Globalization;
using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A button that shows the chosen date (or range) and opens a <see cref="Popover"/> holding a <see cref="Calendar"/>, in the look of shadcn/ui's Date Picker. The
/// state lives in a <see cref="CalendarModel"/>: read <see cref="CalendarModel.Value"/> (or the range) and listen to its events.
/// </summary>
/// <remarks>
/// The button has <c>aria-haspopup="dialog"</c> and the panel is a dialog named by <see cref="AriaLabel"/>. Opening puts focus on the selected day, or today, and
/// Escape closes the panel and returns focus to the button. A single date is chosen and the panel closes; a range stays open until the last date is picked or
/// the person closes it. All members are for the UI thread.
/// </remarks>
public partial class DatePicker
{
    private Action? _changed;
    private CalendarModel? _subscribed;

    /// <summary>The shared state. Required.</summary>
    [Param(Required = true)]
    public partial CalendarModel Model { get; set; }

    /// <summary>The text shown while nothing is chosen. Default <c>Pick a date</c>.</summary>
    [Param]
    public partial string Placeholder { get; set; }

    /// <summary>
    /// A .NET date format for the chosen date, for example <c>"MMM d, yyyy"</c>, used with <see cref="CalendarModel.Culture"/>. Null (the default) uses the culture's long
    /// date for one date, and its short date for both ends of a range.
    /// </summary>
    [Param]
    public partial string? Format { get; set; }

    /// <summary>The button's width as a CSS length. Default <c>212px</c>.</summary>
    [Param]
    public partial string Width { get; set; }

    /// <summary>The button's element id, or null for none.</summary>
    [Param]
    public partial string? TriggerId { get; set; }

    /// <summary>The panel's element id, or null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The accessible name of the button and the panel. Default <c>Choose a date</c>.</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    /// <summary>Whether the button ignores input and is drawn dimmed.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Counts model changes, so the label is read again.</summary>
    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a picker with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public DatePicker()
    {
        Model = new CalendarModel();
        Placeholder = "Pick a date";
        Width = "212px";
        AriaLabel = "Choose a date";
    }

    private bool HasValue => Model.Mode == CalendarMode.Date ? Model.Value is not null : Model.RangeStart is not null;

    private string Text
    {
        get
        {
            CalendarModel m = Model;
            CultureInfo c = m.Culture;
            if (m.Mode == CalendarMode.Date)
            {
                return m.Value is { } d ? d.ToString(Format ?? "D", c) : Placeholder;
            }

            if (m.RangeStart is not { } start)
            {
                return Placeholder;
            }

            string f = Format ?? "d";
            return m.RangeEnd is { } end ? start.ToString(f, c) + " – " + end.ToString(f, c) : start.ToString(f, c) + " –";
        }
    }

    // The button's own width is the outer one: its border (2) and padding (10 and 8) come off.
    private string ContentWidth => "calc(" + Width + " - 20px)";

    private bool IsOpen => Model.Open;

    private ElementRef PanelFocus { get; } = new();

    private string Expanded => Model.Open ? "true" : "false";

    private string PanelName => AriaLabel;

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _changed = () => Revision++;
        _subscribed.Changed += _changed;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _changed;
        }
    }

    private void OpenChanged(bool open)
    {
        if (open)
        {
            // The key-driven day is the chosen one, else today, so the panel opens on what the person most likely wants.
            DateOnly? chosen = Model.Mode == CalendarMode.Date ? Model.Value : Model.RangeStart;
            Model.Focus = chosen ?? Model.Today;
        }

        Model.Open = open;
    }

    private void Picked(DateOnly date)
    {
        if (Model.Mode == CalendarMode.Date || Model.RangeEnd is not null)
        {
            Model.Open = false;
        }
    }
}
