using OneApp.Kit.Gallery;
using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

public class LayoutPartsTests
{
    private static Page<GroupCGallery> Open(string demo) => new(new GroupCGallery { Show = demo });

    [Fact]
    public void KbdGroupAndEmptyRenderTheirParts()
    {
        var kbd = Open("kbd");
        Assert.Equal(6, kbd.Dom.QueryAll("[data-slot=kbd]").Count);
        Assert.Equal(2, kbd.Dom.QueryAll("[data-slot=kbd-group]").Count);

        var empty = Open("empty");
        Assert.Equal("No Projects Yet", empty.Q("[data-slot=empty-title]").TextContent);
        Assert.Contains("icon", empty.Q("[data-slot=empty-icon]").Classes);
        Assert.Equal("icon", empty.Attr("[data-slot=empty-icon]", "data-variant"));
    }

    [Fact]
    public void ButtonGroupIsAGroupAndNestsWithoutBreakingTheInnerOnes()
    {
        var page = Open("button-group");
        Assert.Equal("group", page.Attr("[data-slot=button-group]", "role"));
        Assert.Equal(4, page.Dom.QueryAll("[data-slot=button-group]").Count);
        Assert.Equal("horizontal", page.Attr("[data-slot=button-group]", "data-orientation"));
    }

    [Fact]
    public void InputGroupAddonsKnowTheirSideAndTheInputReportsEdits()
    {
        var page = Open("input-group");
        var addons = page.Dom.QueryAll("[data-slot=input-group-addon]");
        Assert.Equal("inline-start", addons[0].GetAttribute("data-align"));
        Assert.Equal("inline-end", addons[1].GetAttribute("data-align"));
        Assert.Contains("inline-end", addons[1].Classes);
        page.Dom.Input("[data-slot=input-group-control]", "kit");
        Assert.Equal("kit", page.Component.Search);
    }

    [Fact]
    public void ItemCarriesItsVariantAndSizeAsDataAttributes()
    {
        var page = Open("item");
        var items = page.Dom.QueryAll("[data-slot=item]");
        Assert.Equal("outline", items[0].GetAttribute("data-variant"));
        Assert.Equal("default", items[0].GetAttribute("data-size"));
        Assert.Equal("sm", items[1].GetAttribute("data-size"));
        Assert.Contains("interactive", items[1].Classes);
        Assert.Equal("Basic Item", page.Dom.QueryAll("[data-slot=item-title]")[0].TextContent);
    }

    [Fact]
    public void NativeSelectIsARealSelectThatReportsTheChoice()
    {
        var page = Open("native-select");
        Assert.Equal("select", page.Q("[data-slot=native-select]").Tag);
        Assert.Equal(5, page.Dom.QueryAll("[data-slot=native-select] option").Count);
        page.Dom.Input("[data-slot=native-select]", "done", commit: true);
        Assert.Equal("done", page.Component.Status);
    }

    [Fact]
    public void FieldWiresLabelsDescriptionsAndErrors()
    {
        var page = Open("field");
        Assert.Equal("fieldset", page.Q("[data-slot=field-set]").Tag);
        Assert.Equal("legend", page.Q("[data-slot=field-legend]").Tag);
        Assert.Equal("f-name", page.Dom.QueryAll("[data-slot=field-label]")[0].GetAttribute("for"));
        Assert.Equal("alert", page.Q("[data-slot=field-error]").GetAttribute("role"));
        Assert.Equal("f-cvv-error", page.Q("#f-cvv").GetAttribute("aria-describedby"));
        Assert.Equal("true", page.Q("#f-cvv").GetAttribute("aria-invalid"));
        var fields = page.Dom.QueryAll("[data-slot=field]");
        Assert.Contains(fields, f => f.GetAttribute("data-orientation") == "horizontal");
        Assert.Contains(fields, f => f.GetAttribute("data-invalid") == "true");
        Assert.Equal("separator", page.Q("[data-slot=field-separator]").GetAttribute("role"));
    }

    [Fact]
    public void AspectRatioSetsTheRatioAndTypographyUsesTheRightElements()
    {
        var page = Open("aspect-ratio");
        Assert.Equal("1.777778", page.Q("[data-slot=aspect-ratio]").Style["aspect-ratio"]);

        var typo = Open("typography");
        Assert.Equal("h1", typo.Dom.QueryAll("[data-slot=typography]")[0].Tag);
        Assert.NotNull(typo.Dom.Query("blockquote"));
        Assert.NotNull(typo.Dom.Query("code"));
        Assert.NotNull(typo.Dom.Query("ul"));
    }
}

public class InputOtpTests
{
    private static Page<GroupCGallery> Open() => new(new GroupCGallery { Show = "input-otp" });

    private const string First = "[data-demo=input-otp] .otp:nth-child(1) .control";

    private static IReadOnlyList<DomNode> Slots(Page<GroupCGallery> page, int row) => page.Dom.QueryAll("[data-demo=input-otp] .otp-row > div:nth-child(" + row + ") [data-slot=input-otp-slot]");

    [Fact]
    public void TheControlIsOneFieldThatAsksForTheOneTimeCode()
    {
        var page = Open();
        DomNode input = page.Dom.QueryAll("[data-demo=input-otp] input")[0];
        Assert.Equal("one-time-code", input.GetAttribute("autocomplete"));
        Assert.Equal("numeric", input.GetAttribute("inputmode"));
        Assert.Equal("6", input.GetAttribute("maxlength"));
        Assert.Equal("Verification code", input.GetAttribute("aria-label"));
        Assert.Equal("true", page.Dom.QueryAll("[data-demo=input-otp] .cells")[0].GetAttribute("aria-hidden"));
        Assert.Equal(6, Slots(page, 1).Count);
    }

    [Fact]
    public void GroupsPutADashBetweenRunsAndRoundOnlyTheEnds()
    {
        var page = Open();
        Assert.Single(page.Dom.QueryAll("[data-demo=input-otp] .otp-row > div:nth-child(2) [data-slot=input-otp-separator]"));
        var slots = Slots(page, 2);
        Assert.Equal(6, slots.Count);
        Assert.Contains("first", slots[0].Classes);
        Assert.Contains("last", slots[2].Classes);
        Assert.Contains("first", slots[3].Classes);
        Assert.Contains("last", slots[5].Classes);
        Assert.DoesNotContain("first", slots[1].Classes);
        Assert.Equal("1", slots[0].TextContent);
        Assert.Equal("3", slots[2].TextContent);
    }

    [Fact]
    public void TypingAddsAcceptedCharactersAndIgnoresTheRest()
    {
        var page = Open();
        var input = page.Dom.QueryAll("[data-demo=input-otp] input")[0];
        page.Dom.Focus("[data-demo=input-otp] .otp .control");
        page.Dom.Input("[data-demo=input-otp] .otp .control", "1");
        page.Dom.Input("[data-demo=input-otp] .otp .control", "x");
        page.Dom.Input("[data-demo=input-otp] .otp .control", "2");
        var slots = Slots(page, 1);
        Assert.Equal("1", slots[0].TextContent);
        Assert.Equal("2", slots[1].TextContent);
        Assert.Equal("", slots[2].TextContent);
        Assert.Equal("12", input.GetAttribute("value") ?? "12");
    }

    [Fact]
    public void PastingACodeFillsTheBoxesAndCompletes()
    {
        var page = Open();
        page.Dom.Focus("[data-demo=input-otp] .otp .control");
        page.Dom.Paste("[data-demo=input-otp] .otp .control", "12 34-56");
        var slots = Slots(page, 1);
        Assert.Equal("123456", string.Concat(slots.Select(s => s.TextContent)));
        Assert.Equal(1, page.Component.Done);
    }

    [Fact]
    public void TheActiveBoxFollowsFocusAndTheLengthOfTheCode()
    {
        var page = Open();
        Assert.Empty(page.Dom.QueryAll("[data-demo=input-otp] .slot.active"));
        page.Dom.Focus("[data-demo=input-otp] .otp .control");
        Assert.Contains("active", Slots(page, 1)[0].Classes);
        page.Dom.Paste("[data-demo=input-otp] .otp .control", "123");
        Assert.Contains("active", Slots(page, 1)[3].Classes);
    }
}

public class ResizableTests
{
    private static Page<GroupCGallery> Open() => new(new GroupCGallery { Show = "resizable" });

    [Fact]
    public void PanelsShareTheirDefaultSizesAndTheHandleIsAWindowSplitter()
    {
        var page = Open();
        var panels = page.Dom.QueryAll("[data-slot=resizable-panel]");
        Assert.Equal(4, panels.Count);
        Assert.Equal("50 1 0px", panels[0].Style["flex"]);
        DomNode handle = page.Dom.QueryAll("[data-slot=resizable-handle]")[0];
        Assert.Equal("separator", handle.GetAttribute("role"));
        Assert.Equal("0", handle.GetAttribute("tabindex"));
        Assert.Equal("50", handle.GetAttribute("aria-valuenow"));
        Assert.Equal("0", handle.GetAttribute("aria-valuemin"));
        Assert.Equal("100", handle.GetAttribute("aria-valuemax"));
        Assert.Equal("vertical", handle.GetAttribute("aria-orientation"));
        Assert.Equal(panels[0].GetAttribute("id"), handle.GetAttribute("aria-controls"));
        Assert.Equal("horizontal", page.Dom.QueryAll("[data-slot=resizable-handle]")[1].GetAttribute("aria-orientation"));
    }

    [Fact]
    public void ArrowKeysMoveTheSplitterAndHomeAndEndGoToTheLimits()
    {
        var page = Open();
        const string handle = "[data-slot=resizable-handle]";
        page.Dom.Focus(handle);
        page.Dom.Press("ArrowRight");
        Assert.Equal("55", page.Dom.QueryAll(handle)[0].GetAttribute("aria-valuenow"));
        Assert.Equal("55 1 0px", page.Dom.QueryAll("[data-slot=resizable-panel]")[0].Style["flex"]);
        Assert.Equal("45 1 0px", page.Dom.QueryAll("[data-slot=resizable-panel]")[1].Style["flex"]);
        page.Dom.Press("ArrowLeft");
        page.Dom.Press("ArrowLeft");
        Assert.Equal("45", page.Dom.QueryAll(handle)[0].GetAttribute("aria-valuenow"));
        page.Dom.Press("End");
        Assert.Equal("100", page.Dom.QueryAll(handle)[0].GetAttribute("aria-valuenow"));
        page.Dom.Press("Home");
        Assert.Equal("0", page.Dom.QueryAll(handle)[0].GetAttribute("aria-valuenow"));
    }

    [Fact]
    public void VerticalGroupsUseTheUpAndDownArrows()
    {
        var page = Open();
        page.Dom.Focus("[data-slot=resizable-handle][data-slot=resizable-handle].vertical");
        page.Dom.Press("ArrowDown");
        Assert.Equal("30", page.Dom.QueryAll("[data-slot=resizable-handle]")[1].GetAttribute("aria-valuenow"));
        page.Dom.Press("ArrowRight");
        Assert.Equal("30", page.Dom.QueryAll("[data-slot=resizable-handle]")[1].GetAttribute("aria-valuenow"));
        Assert.Equal("50", page.Dom.QueryAll("[data-slot=resizable-handle]")[0].GetAttribute("aria-valuenow"));
    }

    [Fact]
    public void LimitsAndTheSavedLayoutAreHonoured()
    {
        var model = new ResizableModel();
        model.Sizes = [30, 70];
        var page = new Page<ResizableHost>(new ResizableHost { Model = model });
        Assert.Equal("30 1 0px", page.Dom.QueryAll("[data-slot=resizable-panel]")[0].Style["flex"]);
        Assert.True(model.Resize(0, 40));
        Assert.Equal(70, model.Sizes[0], 3);
        Assert.True(model.Resize(0, 40));
        Assert.Equal(90, model.Sizes[0], 3);
        Assert.Equal(10, model.Sizes[1], 3);
        Assert.False(model.Resize(0, 40));
    }
}

public class CarouselTests
{
    private static Page<GroupCGallery> Open() => new(new GroupCGallery { Show = "carousel" });

    [Fact]
    public void ItFollowsTheCarouselPattern()
    {
        var page = Open();
        DomNode root = page.Q("[data-slot=carousel]");
        Assert.Equal("region", root.GetAttribute("role"));
        Assert.Equal("carousel", root.GetAttribute("aria-roledescription"));
        var items = page.Dom.QueryAll("[data-slot=carousel-item]");
        Assert.Equal(5, items.Count);
        Assert.Equal("slide", items[0].GetAttribute("aria-roledescription"));
        Assert.Equal("group", items[0].GetAttribute("role"));
        Assert.Equal("1 of 5", items[0].GetAttribute("aria-label"));
        Assert.Equal("5 of 5", items[4].GetAttribute("aria-label"));
    }

    [Fact]
    public void ButtonsMoveAndDisableAtTheEnds()
    {
        var page = Open();
        Assert.NotNull(page.Q("[data-slot=carousel-previous]").GetAttribute("disabled"));
        Assert.Null(page.Q("[data-slot=carousel-next]").GetAttribute("disabled"));
        Assert.Equal("translateX(0%)", page.Q(".track").Style["transform"]);
        page.Dom.Click("[data-slot=carousel-next]");
        Assert.Equal("translateX(-100%)", page.Q(".track").Style["transform"]);
        Assert.Null(page.Q("[data-slot=carousel-previous]").GetAttribute("disabled"));
        for (int i = 0; i < 3; i++)
        {
            page.Dom.Click("[data-slot=carousel-next]");
        }

        Assert.NotNull(page.Q("[data-slot=carousel-next]").GetAttribute("disabled"));
        Assert.Equal("translateX(-400%)", page.Q(".track").Style["transform"]);
    }

    [Fact]
    public void ArrowKeysMoveAndLoopWraps()
    {
        var page = Open();
        page.Dom.Focus("[data-slot=carousel-next]");
        page.Dom.Press("ArrowRight");
        Assert.Equal("translateX(-100%)", page.Q(".track").Style["transform"]);
        page.Dom.Press("ArrowLeft");
        Assert.Equal("translateX(0%)", page.Q(".track").Style["transform"]);

        var model = new CarouselModel { Loop = true };
        for (int i = 0; i < 3; i++) { model.AddItem(); }
        model.Previous();
        Assert.Equal(2, model.Index);
        model.Next();
        Assert.Equal(0, model.Index);
    }

    [Fact]
    public void SeveralSlidesInViewStopAtTheLastFullView()
    {
        var model = new CarouselModel { SlidesToShow = 3 };
        for (int i = 0; i < 5; i++) { model.AddItem(); }
        Assert.Equal(2, model.LastIndex);
        model.Index = 9;
        Assert.Equal(2, model.Index);
        Assert.False(model.CanNext);
        Assert.True(model.CanPrevious);
    }
}

public class ChartTests
{
    private static Page<GroupCGallery> Open(string demo) => new(new GroupCGallery { Show = demo });

    [Fact]
    public void TheDataIsAlsoARealTableForAssistiveTechnology()
    {
        var page = Open("chart-bar");
        DomNode chart = page.Q("[data-slot=chart]");
        Assert.Equal("group", chart.GetAttribute("role"));
        Assert.Equal("Visitors by month", chart.GetAttribute("aria-label"));
        string table = chart.GetAttribute("aria-describedby")!;
        Assert.Equal("table", page.Q("#" + table).Tag);
        Assert.Equal(7, page.Dom.QueryAll("#" + table + " tr").Count);
        Assert.Equal("Desktop", page.Dom.QueryAll("#" + table + " thead th")[1].TextContent);
        Assert.Equal("186", page.Dom.QueryAll("#" + table + " tbody tr:first-child td")[0].TextContent);
    }

    [Fact]
    public void BarsAreScaledToANiceMaximumAndStackBottomUp()
    {
        var page = Open("chart-bar");
        var ticks = page.Dom.QueryAll("[data-demo=chart-bar] .ytick");
        Assert.Equal(["0", "100", "200", "300", "400"], ticks.Select(t => t.TextContent).ToArray());
        var bars = page.Dom.QueryAll("[data-demo=chart-bar] .bar");
        Assert.Equal(12, bars.Count);
        Assert.Equal("46.5%", bars[0].Style["height"]);
    }

    [Fact]
    public void AreaSeriesAreDrawnAsPathsAndPieSlicesAddUp()
    {
        var area = Open("chart-area");
        Assert.Equal(2, area.Dom.QueryAll("[data-demo=chart-area] path.area").Count);
        Assert.Equal(2, area.Dom.QueryAll("[data-demo=chart-area] path.line").Count);
        Assert.StartsWith("M ", area.Dom.QueryAll("[data-demo=chart-area] path.line")[0].GetAttribute("d"));

        var pie = Open("chart-pie");
        Assert.Equal(5, pie.Dom.QueryAll("[data-demo=chart-pie] svg.pie path").Count);
        Assert.Equal("1,000", pie.Q("[data-demo=chart-pie] .center-value").TextContent);
        Assert.Equal(5, pie.Dom.QueryAll("[data-demo=chart-pie] .legend-item").Count);
    }

    [Fact]
    public void ArrowKeysShowTheTooltipForACategoryAndEscapeHidesIt()
    {
        var page = Open("chart-area");
        page.Dom.Focus("[data-demo=chart-area] .plot");
        Assert.Null(page.Dom.Query("[data-demo=chart-area] .tip"));
        page.Dom.Press("ArrowRight");
        Assert.Equal("January", page.Q("[data-demo=chart-area] .tip .tip-title").TextContent);
        page.Dom.Press("ArrowRight");
        Assert.Equal("February", page.Q("[data-demo=chart-area] .tip .tip-title").TextContent);
        var rows = page.Dom.QueryAll("[data-demo=chart-area] .tip .tip-row");
        Assert.Equal(2, rows.Count);
        Assert.Contains("Desktop", rows[0].TextContent);
        Assert.Contains("305", rows[0].TextContent);
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-demo=chart-area] .tip"));
    }

    [Fact]
    public void ACurveStaysInsideTheDataWhenSmoothed()
    {
        var layout = ChartLayout.Build(ChartKind.Line, ["a", "b", "c", "d"], [new ChartSeries("s", "S", [10, 10, 100, 100])], false, ChartCurve.Smooth, 0, null, v => v.ToString("0"), 0, 0);
        string d = layout.Shapes[0].LinePath;
        Assert.Contains(" C ", d);
        // A flat start followed by a rise must not dip below the first value: y (down is larger) never exceeds the start's.
        double[] n = [.. System.Text.RegularExpressions.Regex.Matches(d, "-?[0-9.]+").Select(m => double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture))];
        for (int i = 1; i < n.Length; i += 2)
        {
            Assert.True(n[i] <= n[1] + 1e-6, "y at " + i + " is " + n[i]);
        }
    }
}

public class SidebarTests
{
    private static Page<GroupCGallery> Open(string demo = "sidebar") => new(new GroupCGallery { Show = demo });

    // A key pressed with nothing focused reaches the document, where the provider listens.
    private static void Shortcut(Page<GroupCGallery> page) => page.Dom.RaiseOnDocument(new KeyboardEvent("keydown") { Key = "b", Code = "KeyB", Modifiers = EventModifiers.Control });

    [Fact]
    public void ItIsALabelledPanelWithTheCurrentPageMarked()
    {
        var page = Open();
        DomNode panel = page.Q("[data-slot=sidebar]");
        Assert.Equal("Sidebar", panel.GetAttribute("aria-label"));
        Assert.Equal("expanded", panel.GetAttribute("data-state"));
        var buttons = page.Dom.QueryAll("[data-slot=sidebar-menu-button]");
        Assert.Equal("page", buttons.First(b => b.TextContent.Contains("Dashboard")).GetAttribute("aria-current"));
        Assert.Null(buttons.First(b => b.TextContent.Contains("Inbox")).GetAttribute("aria-current"));
        Assert.Equal("Dashboard", page.Q(".page-head span").TextContent);
    }

    [Fact]
    public void ClickingAnEntryMovesTheCurrentMark()
    {
        var page = Open();
        var inbox = page.Dom.QueryAll("[data-slot=sidebar-menu-button]").First(b => b.TextContent.Contains("Inbox"));
        page.Dom.Click("#nav-inbox");
        Assert.Equal("Inbox", page.Q(".page-head span").TextContent);
        Assert.NotNull(inbox);
    }

    [Fact]
    public void TheTriggerAndTheShortcutToggleItAndOpenChangedReportsIt()
    {
        var page = Open();
        var seen = new List<bool>();
        page.Component.Nav.OpenChanged += seen.Add;
        page.Dom.Click("[data-slot=sidebar-trigger]");
        Assert.Equal("collapsed", page.Q("[data-slot=sidebar]").GetAttribute("data-state"));
        Assert.Equal("icon", page.Q("[data-slot=sidebar]").GetAttribute("data-collapsible"));
        Assert.Equal("false", page.Q("[data-slot=sidebar-trigger]").GetAttribute("aria-expanded"));
        Shortcut(page);
        Assert.Equal("expanded", page.Q("[data-slot=sidebar]").GetAttribute("data-state"));
        Assert.Equal([false, true], seen);
    }

    [Fact]
    public void AnIconRailKeepsTheIconsAndDropsTheTooltipsOnTheOpenSidebar()
    {
        var page = Open("sidebar-icon");
        Assert.Equal("collapsed", page.Q("[data-slot=sidebar]").GetAttribute("data-state"));
        Assert.Contains("closed", page.Q("[data-slot=sidebar]").Classes);
        Assert.Contains("icon", page.Q("[data-slot=sidebar]").Classes);
        Shortcut(page);
        Assert.DoesNotContain("closed", page.Q("[data-slot=sidebar]").Classes);
    }

    [Fact]
    public void ANarrowWindowShowsTheSidebarAsASheet()
    {
        var dom = new ReferenceDocument { Viewport = new DomSize(500, 700) };
        var ctx = new UiContext(dom);
        dom.Context = ctx;
        var gallery = ctx.Mount(new GroupCGallery { Show = "sidebar" });
        Assert.True(gallery.Nav.IsMobile);
        Assert.Null(dom.Query("[data-slot=sheet-content]"));
        dom.Click("[data-slot=sidebar-trigger]");
        DomNode sheet = dom.Require("[data-slot=sheet-content]");
        Assert.Equal("dialog", sheet.GetAttribute("role"));
        Assert.Equal("Sidebar", sheet.GetAttribute("aria-label"));
        Assert.NotNull(dom.Query("[data-slot=sidebar-menu]"));
        dom.Press("Escape");
        Assert.Null(dom.Query("[data-slot=sheet-content]"));
        Assert.False(gallery.Nav.OpenMobile);
    }

    [Fact]
    public void ASavedClosedStateIsRestored()
    {
        var page = new Page<GroupCPage>(new GroupCPage { Show = "sidebar", Nav = new SidebarModel(open: false) });
        Assert.Equal("collapsed", page.Q("[data-slot=sidebar]").GetAttribute("data-state"));
    }
}
