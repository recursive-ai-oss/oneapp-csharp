using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class CalendarHost
{
    public CalendarModel Day { get; } = new() { Today = new DateOnly(2026, 12, 3), Culture = Calendars.Us };

    public CalendarModel Span { get; } = new(CalendarMode.Range) { Today = new DateOnly(2026, 12, 3), Months = 2, Culture = Calendars.Us };

    public CalendarModel Picker { get; } = new() { Today = new DateOnly(2026, 12, 3), Culture = Calendars.Us };
}

internal static class Calendars
{
    /// <summary>A copy of the invariant culture with the United States' patterns, because the test runs have no culture data (invariant globalization).</summary>
    public static System.Globalization.CultureInfo Us { get; } = Make("MMMM yyyy", "dddd, MMMM d, yyyy", DayOfWeek.Sunday);

    /// <summary>The same with a Monday start and French names, to check that names and the first day come from the culture.</summary>
    public static System.Globalization.CultureInfo Fr { get; } = MakeFr();

    private static System.Globalization.CultureInfo Make(string yearMonth, string longDate, DayOfWeek first)
    {
        var c = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
        c.DateTimeFormat.YearMonthPattern = yearMonth;
        c.DateTimeFormat.LongDatePattern = longDate;
        c.DateTimeFormat.FirstDayOfWeek = first;
        return c;
    }

    private static System.Globalization.CultureInfo MakeFr()
    {
        System.Globalization.CultureInfo c = Make("MMMM yyyy", "dddd d MMMM yyyy", DayOfWeek.Monday);
        c.DateTimeFormat.DayNames = ["dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi"];
        c.DateTimeFormat.ShortestDayNames = ["di", "lu", "ma", "me", "je", "ve", "sa"];
        c.DateTimeFormat.MonthNames = ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre", ""];
        c.DateTimeFormat.MonthGenitiveNames = c.DateTimeFormat.MonthNames;
        return c;
    }
}
