using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

public class CalendarTests
{
    private static readonly DateOnly Dec3 = new(2026, 12, 3);

    private static Page<CalendarHost> Mount() => new(new CalendarHost());

    private static string Cell(string root, string iso) => $"{root} [data-day='{iso}']";

    private static string Active(Page<CalendarHost> p) => p.Dom.ActiveElement?.GetAttribute("aria-label") ?? "none";

    [Fact]
    public void ShowsTheMonthAsAnAriaGridWithLocaleNames()
    {
        var p = Mount();
        Assert.Equal("grid", p.Attr("#one [role=grid]", "role"));
        Assert.Equal("December 2026", p.Attr("#one [role=grid]", "aria-label"));
        Assert.Equal("December 2026", p.Dom.Text("#one .caption"));
        var heads = p.Dom.QueryAll("#one [role=columnheader]");
        Assert.Equal(["Su", "Mo", "Tu", "We", "Th", "Fr", "Sa"], heads.Select(h => h.TextContent).ToArray());
        Assert.Equal("Sunday", heads[0].GetAttribute("aria-label"));
        // December 2026 starts on a Tuesday: two days of November lead the first week.
        Assert.Equal(35, p.Dom.QueryAll("#one [role=gridcell]").Count);
        Assert.True(p.Has(Cell("#one", "2026-11-29"), "outside"));
        Assert.True(p.Has(Cell("#one", "2026-12-03"), "today"));
        Assert.Equal("date", p.Attr(Cell("#one", "2026-12-03") + " button", "aria-current"));
    }

    [Fact]
    public void FirstDayOfTheWeekFollowsTheCulture()
    {
        var p = Mount();
        p.Component.Day.Culture = Calendars.Fr;
        Assert.Equal("lu", p.Dom.QueryAll("#one [role=columnheader]")[0].TextContent);
        Assert.Equal("lundi", p.Dom.QueryAll("#one [role=columnheader]")[0].GetAttribute("aria-label"));
        Assert.Equal("2026-11-30", p.Dom.QueryAll("#one [role=gridcell]")[0].GetAttribute("data-day"));
        Assert.Equal("décembre 2026", p.Dom.Text("#one .caption"));
        Assert.Equal("jeudi 3 décembre 2026", p.Attr(Cell("#one", "2026-12-03") + " button", "aria-label"));
    }

    [Fact]
    public void ClickingADayPicksItAndBindsTheValue()
    {
        var p = Mount();
        DateOnly? seen = null;
        p.Component.Day.ValueChanged += d => seen = d;
        p.Dom.Click(Cell("#one", "2026-12-09") + " button");
        Assert.Equal(new DateOnly(2026, 12, 9), p.Component.Day.Value);
        Assert.Equal(new DateOnly(2026, 12, 9), seen);
        Assert.Equal("true", p.Attr(Cell("#one", "2026-12-09"), "aria-selected"));
        Assert.Equal("false", p.Attr(Cell("#one", "2026-12-10"), "aria-selected"));
        Assert.True(p.Has(Cell("#one", "2026-12-09") + " button", "selected"));
        // Picking another moves the selection.
        p.Dom.Click(Cell("#one", "2026-12-10") + " button");
        Assert.Equal("false", p.Attr(Cell("#one", "2026-12-09"), "aria-selected"));
    }

    [Fact]
    public void TheNavigationButtonsStepTheMonth()
    {
        var p = Mount();
        p.Dom.Click("#one .nav-button:last-child");
        Assert.Equal("January 2027", p.Dom.Text("#one .caption"));
        p.Dom.Click("#one .nav-button:first-child");
        p.Dom.Click("#one .nav-button:first-child");
        Assert.Equal("November 2026", p.Dom.Text("#one .caption"));
    }

    [Fact]
    public void ExactlyOneDayIsInTheTabOrderAndTheArrowsMoveIt()
    {
        var p = Mount();
        Assert.Single(p.Dom.QueryAll("#one button.day[tabindex='0']"));
        Assert.Equal("0", p.Attr(Cell("#one", "2026-12-03") + " button", "tabindex"));
        p.Dom.Focus(Cell("#one", "2026-12-03") + " button");
        p.Dom.Press("ArrowRight");
        Assert.Contains("December 4", Active(p));
        p.Dom.Press("ArrowDown");
        Assert.Contains("December 11", Active(p));
        p.Dom.Press("ArrowLeft");
        p.Dom.Press("ArrowUp");
        Assert.Contains("December 3", Active(p));
        Assert.Single(p.Dom.QueryAll("#one button.day[tabindex='0']"));
        p.Dom.Press("Home");
        Assert.Contains("November 29", Active(p).Replace("Sunday, ", ""), StringComparison.Ordinal);
    }

    [Fact]
    public void HomeAndEndGoToTheEdgesOfTheWeek()
    {
        var p = Mount();
        p.Dom.Focus(Cell("#one", "2026-12-09") + " button");
        p.Dom.Press("Home");
        Assert.Equal("2026-12-06", p.Component.Day.Focus.ToString("yyyy-MM-dd"));
        p.Dom.Press("End");
        Assert.Equal("2026-12-12", p.Component.Day.Focus.ToString("yyyy-MM-dd"));
        Assert.Contains("December 12", Active(p));
    }

    [Fact]
    public void PageKeysChangeMonthAndFocusFollows()
    {
        var p = Mount();
        p.Dom.Focus(Cell("#one", "2026-12-31") + " button");
        p.Dom.Press("PageDown");
        Assert.Equal("January 2027", p.Dom.Text("#one .caption"));
        Assert.Contains("January 31", Active(p));
        p.Dom.Press("PageUp");
        p.Dom.Press("PageUp");
        Assert.Equal("November 2026", p.Dom.Text("#one .caption"));
        Assert.Contains("November 30", Active(p));
        p.Dom.Press("PageUp", EventModifiers.Shift);
        Assert.Equal("November 2025", p.Dom.Text("#one .caption"));
    }

    [Fact]
    public void ArrowingPastTheEdgeOfTheMonthShowsTheNextMonth()
    {
        var p = Mount();
        p.Dom.Focus(Cell("#one", "2026-12-31") + " button");
        p.Dom.Press("ArrowRight");
        Assert.Equal("January 2027", p.Dom.Text("#one .caption"));
        Assert.Contains("January 1", Active(p));
    }

    [Fact]
    public void EnterAndSpacePickTheFocusedDay()
    {
        var p = Mount();
        p.Dom.Focus(Cell("#one", "2026-12-03") + " button");
        p.Dom.Press("ArrowRight");
        p.Key(Cell("#one", "2026-12-04") + " button", "Enter");
        Assert.Equal(new DateOnly(2026, 12, 4), p.Component.Day.Value);
        p.Dom.Press("ArrowRight");
        p.Key(Cell("#one", "2026-12-05") + " button", " ");
        Assert.Equal(new DateOnly(2026, 12, 5), p.Component.Day.Value);
    }

    [Fact]
    public void DisabledDatesCannotBePickedAndStayFocusable()
    {
        var p = Mount();
        p.Component.Day.Min = new DateOnly(2026, 12, 5);
        p.Component.Day.Disabled = d => d.DayOfWeek == DayOfWeek.Sunday;
        Assert.Equal("true", p.Attr(Cell("#one", "2026-12-04"), "aria-disabled"));
        Assert.Equal("true", p.Attr(Cell("#one", "2026-12-06"), "aria-disabled"));
        Assert.Null(p.Attr(Cell("#one", "2026-12-07"), "aria-disabled"));
        p.Dom.Click(Cell("#one", "2026-12-04") + " button");
        p.Dom.Click(Cell("#one", "2026-12-06") + " button");
        Assert.Null(p.Component.Day.Value);
        p.Dom.Click(Cell("#one", "2026-12-07") + " button");
        Assert.Equal(new DateOnly(2026, 12, 7), p.Component.Day.Value);
        // The previous-month button is unavailable: nothing before the minimum can be reached.
        Assert.Equal("true", p.Attr("#one .nav-button:first-child", "aria-disabled"));
        p.Dom.Click("#one .nav-button:first-child");
        Assert.Equal("December 2026", p.Dom.Text("#one .caption"));
    }

    [Fact]
    public void ARangeIsPickedInTwoClicksAndPaintedAsABand()
    {
        var p = Mount();
        Assert.Equal(["December 2026", "January 2027"], p.Dom.QueryAll("#two .caption").Select(c => c.TextContent).ToArray());
        (DateOnly? s, DateOnly? e) seen = default;
        p.Component.Span.RangeChanged += (s, e) => seen = (s, e);
        p.Dom.Click("#two [data-day='2026-12-10'] button");
        Assert.Equal(new DateOnly(2026, 12, 10), p.Component.Span.RangeStart);
        Assert.Null(p.Component.Span.RangeEnd);
        p.Dom.Click("#two [data-day='2026-12-14'] button");
        Assert.Equal((new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 14)), (p.Component.Span.RangeStart!.Value, p.Component.Span.RangeEnd!.Value));
        Assert.Equal((new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 14)), (seen.s!.Value, seen.e!.Value));
        Assert.True(p.Has("#two [data-day='2026-12-10']", "range-start"));
        Assert.True(p.Has("#two [data-day='2026-12-12']", "range-middle"));
        Assert.True(p.Has("#two [data-day='2026-12-14']", "range-end"));
        Assert.Equal("true", p.Attr("#two [data-day='2026-12-12']", "aria-selected"));
        Assert.Equal("false", p.Attr("#two [data-day='2026-12-15']", "aria-selected"));
        // A third click starts over; a click before the start swaps.
        p.Dom.Click("#two [data-day='2026-12-20'] button");
        Assert.Null(p.Component.Span.RangeEnd);
        p.Dom.Click("#two [data-day='2026-12-18'] button");
        Assert.Equal(new DateOnly(2026, 12, 18), p.Component.Span.RangeStart);
        Assert.Equal(new DateOnly(2026, 12, 20), p.Component.Span.RangeEnd);
    }

    [Fact]
    public void ThePickerOpensOnTodayChoosesADateAndEscapeCloses()
    {
        var p = Mount();
        const string trigger = "#picker .trigger button";
        Assert.Equal("Pick a date", p.Dom.Text("#picker [data-slot=date-picker-value]"));
        Assert.Equal("dialog", p.Attr(trigger, "aria-haspopup"));
        Assert.Equal("false", p.Attr(trigger, "aria-expanded"));
        p.Dom.Click(trigger);

        DomNode panel = p.Q("[data-slot=popover-content]");
        Assert.Equal("dialog", panel.GetAttribute("role"));
        Assert.Equal("Since", panel.GetAttribute("aria-label"));
        Assert.Equal("true", p.Attr(trigger, "aria-expanded"));
        Assert.Contains("December 3", Active(p));

        p.Dom.Press("ArrowRight");
        p.Dom.Press("ArrowDown");
        Assert.Contains("December 11", Active(p));
        p.Key("[data-slot=popover-content] [data-day='2026-12-11'] button", "Enter");
        Assert.Equal(new DateOnly(2026, 12, 11), p.Component.Picker.Value);
        Assert.Null(p.Dom.Query("[data-slot=popover-content]"));
        Assert.Equal("Friday, December 11, 2026", p.Dom.Text("#picker [data-slot=date-picker-value]"));
        Assert.True(p.Dom.IsFocused(trigger));

        // Reopened, it starts on the chosen date; Escape closes without changing it.
        p.Dom.Click(trigger);
        Assert.Contains("December 11", Active(p));
        p.Dom.Press("Escape");
        Assert.Null(p.Dom.Query("[data-slot=popover-content]"));
        Assert.Equal(new DateOnly(2026, 12, 11), p.Component.Picker.Value);
        Assert.True(p.Dom.IsFocused(trigger));
    }

    [Fact]
    public void AccessibilityRolesAreOnTheGridAndTheDialog()
    {
        var p = Mount();
        p.Dom.Click("#picker .trigger button");
        DomNode dialog = p.Q("[role=dialog]");
        Assert.NotNull(dialog.GetAttribute("aria-label"));
        Assert.Equal("grid", p.Q("[role=dialog] [role=grid]").GetAttribute("role"));
        Assert.All(p.Dom.QueryAll("[role=dialog] [role=row]"), r => Assert.NotNull(r));
        Assert.Equal(6, p.Dom.QueryAll("[role=dialog] [role=row]").Count);
        Assert.All(p.Dom.QueryAll("[role=dialog] [role=gridcell]"), c => Assert.NotNull(c.GetAttribute("aria-selected")));
    }
}
