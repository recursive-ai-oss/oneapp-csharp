using System.Globalization;
using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One cell of a <see cref="Calendar"/>'s grid, as the template shows it.</summary>
internal sealed class CalendarDayView
{
    public int Key { get; init; }
    public DateOnly Date { get; init; }
    public string Text { get; init; } = "";
    public string Iso { get; init; } = "";
    public string Label { get; init; } = "";
    public bool Outside { get; init; }
    public bool Today { get; init; }
    public bool Selected { get; init; }
    public bool RangeStart { get; init; }
    public bool RangeEnd { get; init; }
    public bool RangeMiddle { get; init; }
    public bool Disabled { get; init; }
    public bool TabStop { get; init; }
}

internal sealed class CalendarWeekView
{
    public int Key { get; init; }
    public List<CalendarDayView> Days { get; init; } = [];
}

internal sealed class CalendarMonthView
{
    public int Key { get; init; }
    public string Caption { get; init; } = "";
    public List<CalendarWeekView> Weeks { get; init; } = [];
}

internal sealed class CalendarWeekday
{
    public int Key { get; init; }
    public string Short { get; init; } = "";
    public string Full { get; init; } = "";
}

/// <summary>
/// A month grid for picking a date or a range of dates, in the look of shadcn/ui's Calendar. It shows the state of a <see cref="CalendarModel"/>: the month or months,
/// today, the selection, the days outside the month and the days that cannot be picked.
/// </summary>
/// <remarks>
/// The markup follows the WAI-ARIA date picker grid pattern: <c>role="grid"</c> named by the month, <c>columnheader</c>s, <c>gridcell</c>s with <c>aria-selected</c>, and one day in the
/// Tab order that the arrow keys move (a day or a week), Home and End (the start and end of the week), Page Up and Page Down (a month, with Shift a year) and Enter or Space pick.
/// Month and day names and the first day of the week come from <see cref="CalendarModel.Culture"/>. All members are for the UI thread.
/// </remarks>
public partial class Calendar
{
    private Action? _changed;
    private CalendarModel? _subscribed;
    private List<CalendarMonthView> _months = [];
    private List<CalendarWeekday> _weekdays = [];
    private bool _dirty = true;
    private DateOnly _stop;
    private readonly ElementRef _root = new();
    private bool _canPrevious = true;
    private bool _canNext = true;

    /// <summary>The shared state. Required.</summary>
    [Param(Required = true)]
    public partial CalendarModel Model { get; set; }

    /// <summary>Whether the calendar has its own border, radius and background, as ui.shadcn.com's Calendar page shows it. Leave it off inside a <see cref="Popover"/>.</summary>
    [Param]
    public partial bool Bordered { get; set; }

    /// <summary>
    /// A reference bound to the calendar's element. Focusing it puts focus on the day in the Tab order, which is how a <see cref="DatePicker"/>'s panel lands on the chosen
    /// date when it opens. Unbound or null leaves the element without a reference.
    /// </summary>
    [Param]
    public partial ElementRef? FocusRef { get; set; }

    /// <summary>Called after the person picks a date with the pointer or the keyboard, with the date. Not called for changes the app makes to the model.</summary>
    [Param]
    public partial Action<DateOnly>? OnSelect { get; set; }

    /// <summary>Counts model changes, so the grid is read again.</summary>
    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a calendar with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public Calendar() => Model = new CalendarModel();

    private IReadOnlyList<CalendarMonthView> Months
    {
        get
        {
            Refresh();
            return _months;
        }
    }

    private IReadOnlyList<CalendarWeekday> Weekdays
    {
        get
        {
            Refresh();
            return _weekdays;
        }
    }

    private bool CanPrevious
    {
        get
        {
            Refresh();
            return _canPrevious;
        }
    }

    private bool CanNext
    {
        get
        {
            Refresh();
            return _canNext;
        }
    }

    private ElementRef Root => FocusRef ?? _root;

    private static string PreviousLabel => "Go to the previous month";

    private static string NextLabel => "Go to the next month";

    private void Refresh()
    {
        if (_dirty)
        {
            Rebuild();
        }
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _changed = () =>
        {
            _dirty = true;
            Revision++;
        };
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

    /// <summary>Rebuilds the view lists. Called by the first read of them and after every model change.</summary>
    private void Rebuild()
    {
        CalendarModel m = Model;
        CultureInfo culture = m.Culture;
        DateTimeFormatInfo fmt = culture.DateTimeFormat;
        DayOfWeek first = fmt.FirstDayOfWeek;

        var weekdays = new List<CalendarWeekday>(7);
        for (int i = 0; i < 7; i++)
        {
            var dow = (DayOfWeek)(((int)first + i) % 7);
            weekdays.Add(new CalendarWeekday { Key = i, Short = fmt.GetShortestDayName(dow), Full = fmt.GetDayName(dow) });
        }

        _weekdays = weekdays;

        // One cell takes the Tab stop: the date the keyboard is on, or when that is not on show, the selection or the first of the month.
        DateOnly stop = m.Focus;
        if (!m.Shows(stop))
        {
            DateOnly? selected = m.Mode == CalendarMode.Date ? m.Value : m.RangeStart;
            stop = selected is { } s && m.Shows(s) ? s : m.Month;
        }

        _stop = stop;
        var months = new List<CalendarMonthView>(m.Months);
        for (int mi = 0; mi < m.Months; mi++)
        {
            if (!CalendarModel.TryAddMonths(m.Month, mi, out DateOnly month))
            {
                break;
            }

            int lead = ((int)month.DayOfWeek - (int)first + 7) % 7;
            DateOnly cursor = month.AddDays(-Math.Min(lead, month.DayNumber));
            int daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);
            int weeks = (lead + daysInMonth + 6) / 7;
            var weekViews = new List<CalendarWeekView>(weeks);
            for (int w = 0; w < weeks; w++)
            {
                var days = new List<CalendarDayView>(7);
                for (int d = 0; d < 7; d++)
                {
                    DateOnly date = cursor.AddDays(w * 7 + d);
                    bool outside = date.Month != month.Month || date.Year != month.Year;
                    bool inRange = m.Mode == CalendarMode.Range && m.RangeStart is { } rs && m.RangeEnd is { } re && date >= rs && date <= re;
                    bool isStart = m.Mode == CalendarMode.Range && m.RangeStart == date;
                    bool isEnd = m.Mode == CalendarMode.Range && (m.RangeEnd ?? m.RangeStart) == date;
                    bool rangeHasSpan = m.Mode == CalendarMode.Range && m.RangeStart is { } a && m.RangeEnd is { } b && b > a;
                    days.Add(new CalendarDayView
                    {
                        Key = mi * 1_000_000 + date.DayNumber,
                        Date = date,
                        Text = date.Day.ToString(culture),
                        Iso = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        Label = date.ToString("D", culture),
                        Outside = outside,
                        Today = date == m.Today,
                        Selected = m.IsSelected(date),
                        RangeStart = isStart && (rangeHasSpan || m.RangeEnd is null),
                        RangeEnd = isEnd && rangeHasSpan,
                        RangeMiddle = inRange && !isStart && !isEnd,
                        Disabled = m.IsDisabled(date),
                        TabStop = !outside && date == stop,
                    });
                }

                weekViews.Add(new CalendarWeekView { Key = mi * 1_000_000 + w, Days = days });
            }

            months.Add(new CalendarMonthView { Key = mi, Caption = month.ToString("Y", culture), Weeks = weekViews });
        }

        _months = months;
        _dirty = false;
        _canPrevious = m.Min is not { } lo || m.Month > lo;
        DateOnly lastShown = m.Month;
        _canNext = !(m.Max is { } hi) || !CalendarModel.TryAddMonths(m.Month, m.Months, out lastShown) || lastShown <= hi;
    }

    // The element itself takes focus only when something asks for it (a date picker opening): the day in the Tab order takes it over.
    private void RootFocused()
    {
        Refresh();
        Model.MoveFocus(_stop);
    }

    private void Previous()
    {
        if (CanPrevious)
        {
            Model.Step(-1);
        }
    }

    private void Next()
    {
        if (CanNext)
        {
            Model.Step(1);
        }
    }

    private void Pick(DateOnly date)
    {
        Model.Select(date);
        OnSelect?.Invoke(date);
    }

    private void Keys(KeyboardEvent e)
    {
        CalendarModel m = Model;
        DateOnly from = m.Focus;
        if ((e.Modifiers & (EventModifiers.Control | EventModifiers.Alt | EventModifiers.Meta)) != 0 || !m.Shows(from))
        {
            return;
        }

        DateOnly to;
        int firstDay = (int)m.Culture.DateTimeFormat.FirstDayOfWeek;
        int offset = ((int)from.DayOfWeek - firstDay + 7) % 7;
        switch (e.Key)
        {
            case "ArrowLeft":
                to = AddDays(from, -1);
                break;
            case "ArrowRight":
                to = AddDays(from, 1);
                break;
            case "ArrowUp":
                to = AddDays(from, -7);
                break;
            case "ArrowDown":
                to = AddDays(from, 7);
                break;
            case "Home":
                to = AddDays(from, -offset);
                break;
            case "End":
                to = AddDays(from, 6 - offset);
                break;
            case "PageUp":
            case "PageDown":
                int sign = e.Key == "PageUp" ? -1 : 1;
                if (!CalendarModel.TryAddMonths(from, sign * ((e.Modifiers & EventModifiers.Shift) != 0 ? 12 : 1), out to))
                {
                    return;
                }

                break;
            default:
                return;
        }

        e.PreventDefault();
        if (to != from)
        {
            m.MoveFocus(to);
        }
    }

    private static DateOnly AddDays(DateOnly d, int days)
    {
        int n = d.DayNumber + days;
        return n < DateOnly.MinValue.DayNumber || n > DateOnly.MaxValue.DayNumber ? d : DateOnly.FromDayNumber(n);
    }
}
