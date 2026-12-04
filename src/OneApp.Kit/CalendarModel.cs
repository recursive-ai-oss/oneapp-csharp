using System.Globalization;

namespace OneApp.Kit;

/// <summary>How a <see cref="Calendar"/> selects dates.</summary>
public enum CalendarMode
{
    /// <summary>One date: <see cref="CalendarModel.Value"/>.</summary>
    Date,

    /// <summary>A first and a last date: <see cref="CalendarModel.RangeStart"/> and <see cref="CalendarModel.RangeEnd"/>.</summary>
    Range,
}

/// <summary>
/// The shared state of one <see cref="Calendar"/> or <see cref="DatePicker"/>: the selected date or range, the month on show, the date the keyboard is on and the
/// rules that make dates unavailable. The app creates one, passes it as <c>Model</c>, and may read or set anything on it at any time.
/// </summary>
/// <remarks>
/// Dates are <see cref="DateOnly"/>: no time zone, no time of day. Names and the first day of the week come from <see cref="Culture"/>. Not thread-safe; use it on the
/// UI thread like the components that share it.
/// </remarks>
public sealed class CalendarModel
{
    private DateOnly? _value;
    private DateOnly? _start;
    private DateOnly? _end;
    private DateOnly _month;
    private DateOnly _focus;
    private DateOnly _today;
    private CultureInfo _culture = CultureInfo.CurrentCulture;
    private int _months = 1;
    private DateOnly? _min;
    private DateOnly? _max;
    private Func<DateOnly, bool>? _disabled;
    private bool _open;
    private DateOnly? _pendingFocus;

    /// <summary>Creates a model that selects one date, showing the month of today.</summary>
    public CalendarModel() : this(CalendarMode.Date)
    {
    }

    /// <summary>Creates a model that shows the month of today.</summary>
    /// <param name="mode">How dates are selected.</param>
    public CalendarModel(CalendarMode mode)
    {
        Mode = mode;
        _today = DateOnly.FromDateTime(DateTime.Now);
        _focus = _today;
        _month = FirstOfMonth(_today);
    }

    /// <summary>How dates are selected. Fixed when the model is created.</summary>
    public CalendarMode Mode { get; }

    /// <summary>The selected date in <see cref="CalendarMode.Date"/>, or null. Setting it shows that date's month and raises <see cref="Changed"/> and <see cref="ValueChanged"/> when it differs. Ignored in range mode.</summary>
    public DateOnly? Value
    {
        get => _value;
        set
        {
            if (Mode == CalendarMode.Date && _value != value)
            {
                _value = value;
                if (value is { } d)
                {
                    _focus = d;
                    ShowDate(d);
                }

                Changed?.Invoke();
                ValueChanged?.Invoke(value);
            }
        }
    }

    /// <summary>The first date of the range in <see cref="CalendarMode.Range"/>, or null.</summary>
    public DateOnly? RangeStart => Mode == CalendarMode.Range ? _start : null;

    /// <summary>The last date of the range, or null while only the first has been picked.</summary>
    public DateOnly? RangeEnd => Mode == CalendarMode.Range ? _end : null;

    /// <summary>Sets the range. Dates given out of order are swapped. Raises <see cref="Changed"/> and <see cref="RangeChanged"/> when it differs. Does nothing in date mode.</summary>
    /// <param name="start">The first date, or null for none.</param>
    /// <param name="end">The last date, or null while only the first is picked.</param>
    public void SetRange(DateOnly? start, DateOnly? end)
    {
        if (Mode != CalendarMode.Range)
        {
            return;
        }

        if (start is { } s && end is { } e && e < s)
        {
            (start, end) = (end, start);
        }

        if (_start != start || _end != end)
        {
            _start = start;
            _end = end;
            if (start is { } shown)
            {
                _focus = shown;
                ShowDate(shown);
            }

            Changed?.Invoke();
            RangeChanged?.Invoke(start, end);
        }
    }

    /// <summary>The first day of the first month on show. Setting any date moves to the first of its month.</summary>
    public DateOnly Month
    {
        get => _month;
        set
        {
            DateOnly m = FirstOfMonth(value);
            if (_month != m)
            {
                _month = m;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>How many months show side by side, 1 to 3. Default 1.</summary>
    public int Months
    {
        get => _months;
        set
        {
            int n = Math.Clamp(value, 1, 3);
            if (_months != n)
            {
                _months = n;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>The date the keyboard is on: the one grid cell in the Tab order. Setting it moves the month on show to include it.</summary>
    public DateOnly Focus
    {
        get => _focus;
        set
        {
            if (_focus != value)
            {
                _focus = value;
                ShowDate(value);
                Changed?.Invoke();
            }
        }
    }

    /// <summary>The date drawn as today. It starts as the local date and is settable so that an app (or a test) can pin it; a calendar nobody has used yet moves to the new date.</summary>
    public DateOnly Today
    {
        get => _today;
        set
        {
            if (_today != value)
            {
                // A calendar nobody has moved around in yet follows the new today.
                if (_focus == _today && _value is null && _start is null)
                {
                    _focus = value;
                    if (!Shows(value))
                    {
                        _month = FirstOfMonth(value);
                    }
                }

                _today = value;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>The earliest date that can be picked, or null for no limit.</summary>
    public DateOnly? Min
    {
        get => _min;
        set
        {
            if (_min != value)
            {
                _min = value;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>The latest date that can be picked, or null for no limit.</summary>
    public DateOnly? Max
    {
        get => _max;
        set
        {
            if (_max != value)
            {
                _max = value;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>
    /// A rule that makes more dates unavailable (weekends, booked days). It is called for the dates on show and must be fast and free of side effects. Assigning it
    /// refreshes the calendar; change what it answers by assigning again.
    /// </summary>
    public Func<DateOnly, bool>? Disabled
    {
        get => _disabled;
        set
        {
            _disabled = value;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// The culture whose month names, day names, first day of the week and date formats are used. Default <see cref="CultureInfo.CurrentCulture"/>. An app that runs in
    /// globalization-invariant mode has only the invariant culture; the calendar then shows English names with the United States' month, year and date order and a
    /// Sunday start, which is what the invariant culture lacks. Set a culture from <see cref="CultureInfo.CreateSpecificCulture(string)"/>, or a modified copy of the invariant one, to override.
    /// </summary>
    public CultureInfo Culture
    {
        get => _culture.Name.Length == 0 && ReferenceEquals(_culture, CultureInfo.InvariantCulture) ? InvariantFallback : _culture;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!ReferenceEquals(_culture, value))
            {
                _culture = value;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>Whether a <see cref="DatePicker"/>'s panel is showing. Setting it raises <see cref="Changed"/> and <see cref="OpenChanged"/> when it differs.</summary>
    public bool Open
    {
        get => _open;
        set
        {
            if (_open != value)
            {
                _open = value;
                Changed?.Invoke();
                OpenChanged?.Invoke(value);
            }
        }
    }

    private static readonly CultureInfo InvariantFallback = MakeFallback();

    private static CultureInfo MakeFallback()
    {
        var c = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        DateTimeFormatInfo f = c.DateTimeFormat;
        f.YearMonthPattern = "MMMM yyyy";
        f.LongDatePattern = "dddd, MMMM d, yyyy";
        f.ShortDatePattern = "M/d/yyyy";
        f.FirstDayOfWeek = DayOfWeek.Sunday;
        return c;
    }

    /// <summary>Raised after anything the calendar shows changes, for the components that show it.</summary>
    public event Action? Changed;

    /// <summary>Raised with the new date after <see cref="Value"/> changes, for the app.</summary>
    public event Action<DateOnly?>? ValueChanged;

    /// <summary>Raised with the new first and last dates after the range changes, for the app.</summary>
    public event Action<DateOnly?, DateOnly?>? RangeChanged;

    /// <summary>Raised with the new state after <see cref="Open"/> changes, for the app.</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>Raised when the key handling wants the cell of a date on show to take focus.</summary>
    internal event Action<DateOnly>? FocusRequested;

    /// <summary>Whether a date cannot be picked: outside <see cref="Min"/> and <see cref="Max"/>, or refused by <see cref="Disabled"/>.</summary>
    /// <param name="date">The date to test.</param>
    /// <returns>True when the date is unavailable.</returns>
    public bool IsDisabled(DateOnly date) => (_min is { } lo && date < lo) || (_max is { } hi && date > hi) || (_disabled?.Invoke(date) ?? false);

    /// <summary>Picks a date as a click would: sets <see cref="Value"/>, or starts or completes the range. Unavailable dates are ignored.</summary>
    /// <param name="date">The date to pick.</param>
    public void Select(DateOnly date)
    {
        if (IsDisabled(date))
        {
            return;
        }

        _focus = date;
        if (Mode == CalendarMode.Date)
        {
            Value = date;
            return;
        }

        if (_start is null || _end is not null)
        {
            SetRange(date, null);
        }
        else if (date < _start)
        {
            SetRange(date, _start);
        }
        else
        {
            SetRange(_start, date);
        }
    }

    /// <summary>Whether a date is the selected date or inside the selected range.</summary>
    /// <param name="date">The date to test.</param>
    /// <returns>True when selected.</returns>
    public bool IsSelected(DateOnly date) => Mode == CalendarMode.Date ? _value == date : _start is { } s && date >= s && date <= (_end ?? s);

    /// <summary>Moves one month back or forward, keeping the date the keyboard is on at the same day of the month where it exists.</summary>
    /// <param name="months">The number of months; negative goes back.</param>
    public void Step(int months)
    {
        if (!TryAddMonths(_month, months, out DateOnly m) || !TryAddMonths(_focus, months, out DateOnly f))
        {
            return;
        }

        _month = m;
        _focus = f;
        Changed?.Invoke();
    }

    /// <summary>Adds months without throwing at the ends of the supported date range.</summary>
    internal static bool TryAddMonths(DateOnly d, int months, out DateOnly result)
    {
        long index = (long)d.Year * 12 + (d.Month - 1) + months;
        if (index < 12 || index >= 9999L * 12)
        {
            result = d;
            return false;
        }

        int year = (int)(index / 12);
        int month = (int)(index % 12) + 1;
        result = new DateOnly(year, month, Math.Min(d.Day, DateTime.DaysInMonth(year, month)));
        return true;
    }

    internal bool Shows(DateOnly date)
    {
        return date >= _month && date.Year * 12 + date.Month < _month.Year * 12 + _month.Month + _months;
    }

    /// <summary>Moves the keyboard to a date and asks its cell to take focus, showing its month first when it is not on show.</summary>
    internal void MoveFocus(DateOnly date)
    {
        bool shown = Shows(date);
        _focus = date;
        if (!shown)
        {
            _pendingFocus = date;
            // Keep the month the person was looking at on the same side: a date before the shown months becomes the first, a later one the last.
            _month = date < _month || !TryAddMonths(FirstOfMonth(date), 1 - _months, out DateOnly last) ? FirstOfMonth(date) : last;
            Changed?.Invoke();
            return;
        }

        Changed?.Invoke();
        FocusRequested?.Invoke(date);
    }

    /// <summary>Called by a cell that just came on screen: true when it is the one that should take focus now.</summary>
    internal bool TakePendingFocus(DateOnly date)
    {
        if (_pendingFocus == date)
        {
            _pendingFocus = null;
            return true;
        }

        return false;
    }

    internal static DateOnly FirstOfMonth(DateOnly d) => new(d.Year, d.Month, 1);

    private void ShowDate(DateOnly d)
    {
        if (!Shows(d))
        {
            _month = FirstOfMonth(d);
        }

    }
}
