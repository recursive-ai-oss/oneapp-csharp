using System.Globalization;
using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>The kit's calendars and date pickers on a themed page, for comparing them with reference captures. The dates are pinned so captures repeat.</summary>
public partial class CalendarGallery
{
    private static readonly CultureInfo Us = MakeCulture();

    private static readonly DateOnly Today = new(2026, 12, 3);

    /// <summary>Whether the dark tokens apply.</summary>
    [Param]
    public partial bool Dark { get; set; }

    /// <summary>The picker to start open: <c>date</c> or <c>range</c>. Null shows both closed.</summary>
    [Param]
    public partial string? Show { get; set; }

    /// <summary>A calendar with today selected.</summary>
    public CalendarModel OneDay { get; } = new() { Today = Today, Culture = Us, Value = Today };

    /// <summary>A two-month range calendar.</summary>
    public CalendarModel Span { get; } = new(CalendarMode.Range) { Today = Today, Culture = Us, Months = 2 };

    /// <summary>A calendar with weekends and the past unavailable.</summary>
    public CalendarModel Limited { get; } = new() { Today = Today, Culture = Us, Min = new DateOnly(2026, 12, 8) };

    /// <summary>A date picker with nothing chosen.</summary>
    public CalendarModel PickDate { get; } = new() { Today = Today, Culture = Us };

    /// <summary>A date picker for a range.</summary>
    public CalendarModel PickRange { get; } = new(CalendarMode.Range) { Today = Today, Culture = Us, Months = 2 };

    /// <summary>A date picker with a date chosen.</summary>
    public CalendarModel Chosen { get; } = new() { Today = Today, Culture = Us, Value = new DateOnly(2026, 12, 9) };

    /// <summary>Creates the page.</summary>
    public CalendarGallery()
    {
        Span.SetRange(new DateOnly(2026, 1, 20), new DateOnly(2026, 2, 9));
        Span.Month = new DateOnly(2026, 1, 1);
        Limited.Disabled = d => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        PickRange.SetRange(new DateOnly(2026, 1, 20), new DateOnly(2026, 2, 9));
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        if (Show == "date")
        {
            PickDate.Open = true;
        }
        else if (Show == "range")
        {
            PickRange.Open = true;
        }
        else if (Show == "chosen")
        {
            Chosen.Open = true;
        }
    }

    // The invariant culture has the wrong month/year order and a different long date; the page pins United States patterns so captures do not depend on the host's culture data.
    private static CultureInfo MakeCulture()
    {
        var c = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        c.DateTimeFormat.YearMonthPattern = "MMMM yyyy";
        c.DateTimeFormat.LongDatePattern = "MMMM d, yyyy";
        c.DateTimeFormat.ShortDatePattern = "MMM dd, yyyy";
        return c;
    }
}
