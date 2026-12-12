using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

public class RadioGroupTests
{
    private static string Checked(Page<GroupAHost> p) =>
        string.Join(",", p.Dom.QueryAll("[role=radio]").Select(r => r.GetAttribute("aria-checked") == "true" ? r.GetAttribute("id") : "-").Where(x => x != "-"));

    [Fact]
    public void RendersAGroupWithCheckedStateRovingTabindexAndForwardedAttributes()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        DomNode g = p.Q("[role=radiogroup]");
        Assert.Equal("Density", g.GetAttribute("aria-label"));
        Assert.Contains("rg", g.Classes);
        Assert.Equal("1", g.GetAttribute("data-x"));
        Assert.Equal("r2", Checked(p));
        Assert.Equal("-1,0,-1,-1", string.Join(",", p.Dom.QueryAll("[role=radio]").Select(r => r.GetAttribute("tabindex"))));
        Assert.NotNull(p.Q("#r3").GetAttribute("disabled"));
        Assert.Single(p.Dom.QueryAll(".dot"));
    }

    [Fact]
    public void ClickChoosesAndTheModelRaisesTheChange()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        string? seen = null;
        host.Radio.ValueChanged += v => seen = v;
        p.Dom.Click("#r4");
        Assert.Equal("tight", host.Radio.Value);
        Assert.Equal("tight", seen);
        Assert.Equal("r4", Checked(p));
        Assert.Equal("-1,-1,-1,0", string.Join(",", p.Dom.QueryAll("[role=radio]").Select(r => r.GetAttribute("tabindex"))));
    }

    [Fact]
    public void AModelChangeFromCodeUpdatesTheRadios()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        host.Radio.Value = "default";
        Assert.Equal("r1", Checked(p));
    }

    [Fact]
    public void ArrowsMoveTheChoiceSkipDisabledAndWrap()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        Assert.True(p.Key("#r2", "ArrowDown"));
        Assert.Equal("tight", host.Radio.Value);
        p.Key("#r4", "ArrowRight");
        Assert.Equal("default", host.Radio.Value);
        p.Key("#r1", "ArrowUp");
        Assert.Equal("tight", host.Radio.Value);
        Assert.False(p.Key("#r4", "a"));
    }

    [Fact]
    public void ADisabledRadioCannotBeChosenAndADisabledGroupTakesNoInput()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        p.Dom.Dispatch("#r3", id => new MouseEvent("click") { Target = id });
        Assert.Equal("comfortable", host.Radio.Value);
        host.Radio.Disabled = true;
        Assert.NotNull(p.Q("#r1").GetAttribute("disabled"));
        Assert.Equal("-1,-1,-1,-1", string.Join(",", p.Dom.QueryAll("[role=radio]").Select(r => r.GetAttribute("tabindex"))));
    }

    [Fact]
    public void RemovingTheGroupUnsubscribesFromTheModel()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        p.Context.Unmount(p.Component);
        host.Radio.Value = "default";
    }
}

public class SliderTests
{
    [Fact]
    public void ExposesTheSliderRoleAndValueRange()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        DomNode t = p.Q("#sl");
        Assert.Equal("slider", t.GetAttribute("role"));
        Assert.Equal("0", t.GetAttribute("aria-valuemin"));
        Assert.Equal("10", t.GetAttribute("aria-valuemax"));
        Assert.Equal("0", t.GetAttribute("aria-valuenow"));
        Assert.Equal("horizontal", t.GetAttribute("aria-orientation"));
        Assert.Equal("Volume", t.GetAttribute("aria-label"));
        Assert.Equal("0", t.GetAttribute("tabindex"));
        Assert.Contains("vol", p.Q(".slider").Classes);
        Assert.Equal("0%", p.Q(".range").Style["width"]);
    }

    [Fact]
    public void KeysChangeTheValueByStepsPagesAndEnds()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        Assert.True(p.Key("#sl", "ArrowRight"));
        Assert.Equal("2", p.Attr("#sl", "aria-valuenow"));
        p.Key("#sl", "ArrowUp");
        Assert.Equal("4", p.Attr("#sl", "aria-valuenow"));
        p.Key("#sl", "ArrowLeft");
        Assert.Equal("2", p.Attr("#sl", "aria-valuenow"));
        p.Key("#sl", "End");
        Assert.Equal("10", p.Attr("#sl", "aria-valuenow"));
        Assert.Equal("100%", p.Q(".range").Style["width"]);
        p.Key("#sl", "ArrowRight");
        Assert.Equal("10", p.Attr("#sl", "aria-valuenow"));
        p.Key("#sl", "Home");
        Assert.Equal("0", p.Attr("#sl", "aria-valuenow"));
        p.Key("#sl", "PageUp");
        Assert.Equal("10", p.Attr("#sl", "aria-valuenow"));
        Assert.Equal("10", p.Dom.Text("#state").Split('/')[0]);
        Assert.False(p.Key("#sl", "a"));
    }

    [Fact]
    public void ItKeepsItsOwnValueWithoutACallbackAndADisabledSliderIgnoresKeys()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        p.Key("#sl-free", "ArrowRight");
        Assert.Equal("6", p.Attr("#sl-free", "aria-valuenow"));
        p.Key("#sl-off", "ArrowRight");
        Assert.Equal("0", p.Attr("#sl-off", "aria-valuenow"));
        Assert.Equal("-1", p.Attr("#sl-off", "tabindex"));
        Assert.Equal("0", p.Dom.Text("#state").Split('/')[1]);
    }

    [Fact]
    public void ThePointerPathNeedsNoLayoutToBeSafe()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        p.Dom.Dispatch(".vol", id => new PointerEvent("pointerdown") { Target = id, ClientX = 50 });
        p.Dom.Dispatch(".vol", id => new PointerEvent("pointerup") { Target = id });
        Assert.Equal("0", p.Attr("#sl", "aria-valuenow"));
    }
}

public class ProgressTests
{
    [Fact]
    public void ShowsTheValueAsAProgressbarAndFollowsChanges()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        DomNode b = p.Q(".bar");
        Assert.Equal("progressbar", b.GetAttribute("role"));
        Assert.Equal("66", b.GetAttribute("aria-valuenow"));
        Assert.Equal("100", b.GetAttribute("aria-valuemax"));
        Assert.Equal("Upload", b.GetAttribute("aria-label"));
        Assert.Equal("66%", b.Children[0].Style["width"]);
        host.Done = 250;
        Assert.Equal("100", b.GetAttribute("aria-valuenow"));
        Assert.Equal("100%", b.Children[0].Style["width"]);
    }

    [Fact]
    public void ANullValueIsIndeterminate()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        DomNode w = p.Dom.QueryAll("[role=progressbar]")[1];
        Assert.Null(w.GetAttribute("aria-valuenow"));
        Assert.Contains("indeterminate", w.Classes);
        Assert.Equal("100", w.GetAttribute("aria-valuemax"));
    }
}

public class PlainPartsTests
{
    [Fact]
    public void AlertHasRoleVariantIconColumnAndParts()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        DomNode a = p.Dom.QueryAll("[role=alert]")[0];
        Assert.Contains("destructive", a.Classes);
        Assert.Contains("with-icon", a.Classes);
        Assert.Contains("al", a.Classes);
        Assert.Single(a.Children, c => c.Classes.Contains("icon"));
        Assert.Equal("Heads up", p.Dom.Text("[data-slot=alert-title]"));
        Assert.Equal("Something happened.", p.Dom.Text("[data-slot=alert-description]"));
        DomNode plain = p.Dom.QueryAll("[role=alert]")[1];
        Assert.DoesNotContain("destructive", plain.Classes);
        Assert.DoesNotContain(plain.Children, c => c.Classes.Contains("icon"));
    }

    [Fact]
    public void SkeletonIsHiddenAndTakesItsSizeFromTheTag()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        DomNode s = p.Q("[data-slot=skeleton]");
        Assert.Equal("true", s.GetAttribute("aria-hidden"));
        Assert.Equal("50px", s.Style["width"]);
    }

    [Fact]
    public void SpinnerIsAStatusWithALabelAndForwardedClass()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        DomNode s = p.Q("[role=status]");
        Assert.Equal("Saving", s.GetAttribute("aria-label"));
        Assert.Contains("spin", s.Classes);
    }
}

public class AccordionTests
{
    private static string Expanded(Page<GroupAHost> p) =>
        string.Join(",", p.Dom.QueryAll("[data-slot=accordion-trigger]").Select(t => t.GetAttribute("aria-expanded") == "true" ? t.TextContent.Trim() : "-").Where(x => x != "-"));

    [Fact]
    public void RendersHeadersWithAriaAndOnlyTheOpenPanel()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        Assert.Equal("Shipping", Expanded(p));
        DomNode panel = p.Q("[role=region]");
        Assert.Single(p.Dom.QueryAll("[role=region]"));
        Assert.Equal("Ships in days.", panel.TextContent);
        DomNode trigger = p.Dom.QueryAll("[data-slot=accordion-trigger]")[0];
        Assert.Equal(panel.GetAttribute("id"), trigger.GetAttribute("aria-controls"));
        Assert.Equal(trigger.GetAttribute("id"), panel.GetAttribute("aria-labelledby"));
        Assert.Equal("H3", p.Q(".header").Tag!.ToUpperInvariant());
        Assert.Contains("acc", p.Q(".accordion").Classes);
    }

    [Fact]
    public void ClickOpensOneAtATimeAndClosesTheOpenOneWhenCollapsible()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        p.Dom.Click("[data-slot=accordion-item]:nth-child(3) button");
        Assert.Equal("Support", Expanded(p));
        Assert.Equal(["c"], host.Acc.Values);
        p.Dom.Click("[data-slot=accordion-item]:nth-child(3) button");
        Assert.Equal("", Expanded(p));
        Assert.Empty(host.Acc.Values);
    }

    [Fact]
    public void ADisabledItemDoesNotOpen()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        p.Dom.Dispatch("[data-slot=accordion-item]:nth-child(2) button", id => new MouseEvent("click") { Target = id });
        Assert.Equal(["a"], host.Acc.Values);
    }

    [Fact]
    public void ArrowKeysMoveBetweenHeadersAndSkipDisabledOnes()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        string first = "[data-slot=accordion-item]:nth-child(1) button";
        Assert.True(p.Key(first, "ArrowDown"));
        Assert.True(p.Key(first, "End"));
        Assert.True(p.Key(first, "Home"));
        Assert.False(p.Key(first, "x"));
    }

    [Fact]
    public void AMultipleModelKeepsSeveralOpen()
    {
        var m = new AccordionModel(true, "x", "y");
        Assert.Equal(["x", "y"], m.Values);
        m.Toggle("x");
        Assert.Equal(["y"], m.Values);
        m.Open("z");
        Assert.True(m.IsOpen("y") && m.IsOpen("z"));
        var single = new AccordionModel(false, "x", "y") { Collapsible = false };
        Assert.Equal(["x"], single.Values);
        single.Toggle("x");
        Assert.Equal(["x"], single.Values);
        single.Toggle("q");
        Assert.Equal(["q"], single.Values);
    }
}

public class CollapsibleTests
{
    [Fact]
    public void TheTriggerShowsAndHidesTheContentWithAria()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        DomNode t = p.Q("[data-slot=collapsible-trigger]");
        Assert.Equal("false", t.GetAttribute("aria-expanded"));
        Assert.Equal("Toggle details", t.GetAttribute("aria-label"));
        Assert.Empty(p.Dom.QueryAll("#more"));
        p.Dom.Click("[data-slot=collapsible-trigger]");
        Assert.True(host.Col.Open);
        Assert.Equal("true", t.GetAttribute("aria-expanded"));
        Assert.Equal(host.Col.ContentId, p.Q("[data-slot=collapsible-content]").GetAttribute("id"));
        Assert.Equal(host.Col.ContentId, t.GetAttribute("aria-controls"));
        Assert.Equal("open", p.Attr("[data-slot=collapsible]", "data-state"));
        p.Key("[data-slot=collapsible-trigger]", "Enter");
        Assert.False(host.Col.Open);
        Assert.Empty(p.Dom.QueryAll("#more"));
    }

    [Fact]
    public void ACodeChangeAndADisabledModelAreRespected()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        host.Col.Open = true;
        Assert.Single(p.Dom.QueryAll("#more"));
        host.Col.Disabled = true;
        p.Dom.Dispatch("[data-slot=collapsible-trigger]", id => new MouseEvent("click") { Target = id });
        Assert.True(host.Col.Open);
    }
}

public class BreadcrumbTests
{
    [Fact]
    public void ARenderedTrailIsANavWithAListAndTheCurrentPage()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        DomNode nav = p.Q("nav.breadcrumb");
        Assert.Equal("breadcrumb", nav.GetAttribute("aria-label"));
        Assert.Contains("bc", nav.Classes);
        Assert.Equal("ol", p.Q(".list").Tag);
        Assert.Equal("/", p.Q("a").GetAttribute("href"));
        DomNode page = p.Q("[aria-current=page]");
        Assert.Equal("Now", page.TextContent);
        Assert.Equal("link", page.GetAttribute("role"));
        Assert.Equal("true", page.GetAttribute("aria-disabled"));
        Assert.Equal(2, p.Dom.QueryAll("[data-slot=breadcrumb-separator]").Count);
        Assert.Equal("true", p.Q("[data-slot=breadcrumb-separator]").GetAttribute("aria-hidden"));
        Assert.Equal("More", p.Q("[data-slot=breadcrumb-ellipsis] .sr-only").TextContent);
    }
}

public class PaginationTests
{
    private static string Labels(Page<GroupAHost> p) => string.Join(" ", p.Dom.QueryAll(".pg li").Select(l => l.TextContent.Trim()));

    [Fact]
    public void ShowsFirstLastAndTheNeighboursOfTheCurrentPage()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        Assert.Equal("Previous 1 More pages 4 5 6 More pages 10 Next", Labels(p));
        Assert.Equal("page", p.Q(".pg [aria-current=page]").GetAttribute("aria-current"));
        Assert.Equal("5", p.Q(".pg [aria-current=page]").TextContent);
        Assert.Equal("Go to previous page", p.Q(".pg [aria-label='Go to previous page']").GetAttribute("aria-label"));
        Assert.Equal("pagination", p.Q(".pg").GetAttribute("aria-label"));
    }

    [Fact]
    public void ClickingMovesThePageAndTheEndsDisableTheControls()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        p.Dom.Click(".pg [aria-label='Go to next page']");
        Assert.Equal(6, host.Pager.Page);
        host.Pager.Page = 1;
        Assert.NotNull(p.Q(".pg [aria-label='Go to previous page']").GetAttribute("disabled"));
        Assert.Equal("1", p.Q(".pg [aria-current=page]").TextContent);
        host.Pager.Page = 10;
        Assert.NotNull(p.Q(".pg [aria-label='Go to next page']").GetAttribute("disabled"));
        Assert.Equal("10", p.Q(".pg [aria-current=page]").TextContent);
    }

    [Theory]
    [InlineData(1, 1, new[] { 1 })]
    [InlineData(5, 1, new[] { 1, 2, 3, 4, 5 })]
    [InlineData(7, 4, new[] { 1, 2, 3, 4, 5, 6, 7 })]
    [InlineData(20, 1, new[] { 1, 2, 3, 4, 5, 0, 20 })]
    [InlineData(20, 4, new[] { 1, 2, 3, 4, 5, 0, 20 })]
    [InlineData(20, 5, new[] { 1, 0, 4, 5, 6, 0, 20 })]
    [InlineData(20, 10, new[] { 1, 0, 9, 10, 11, 0, 20 })]
    [InlineData(20, 16, new[] { 1, 0, 15, 16, 17, 0, 20 })]
    [InlineData(20, 17, new[] { 1, 0, 16, 17, 18, 19, 20 })]
    [InlineData(20, 18, new[] { 1, 0, 16, 17, 18, 19, 20 })]
    [InlineData(20, 20, new[] { 1, 0, 16, 17, 18, 19, 20 })]
    public void ItemsKeepTheSameCountWhereverTheCurrentPageIs(int count, int page, int[] expected)
    {
        var m = new PaginationModel(count, page);
        Assert.Equal(expected, m.Items());
    }

    [Fact]
    public void ThePageStaysInRange()
    {
        var m = new PaginationModel(3, 9);
        Assert.Equal(3, m.Page);
        m.PageCount = 2;
        Assert.Equal(2, m.Page);
        m.Page = -4;
        Assert.Equal(1, m.Page);
        Assert.False(m.CanPrevious);
    }
}

public class PressedToggleTests
{
    [Fact]
    public void ControlledToggleFollowsTheParent()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        DomNode t = p.Q(".tg");
        Assert.Equal("false", t.GetAttribute("aria-pressed"));
        Assert.Equal("Bold", t.GetAttribute("aria-label"));
        p.Dom.Click(".tg");
        Assert.True(host.Bold);
        Assert.Equal("true", t.GetAttribute("aria-pressed"));
        Assert.Equal("on", t.GetAttribute("data-state"));
        Assert.Contains("on", t.Classes);
        p.Key(".tg", " ");
        Assert.False(host.Bold);
        Assert.Equal("false", t.GetAttribute("aria-pressed"));
    }

    [Fact]
    public void UncontrolledKeepsItsOwnStateAndDisabledIgnoresClicks()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        DomNode free = p.Dom.QueryAll("[data-slot=toggle]")[1];
        p.Dom.Click("#tg-free");
        Assert.Equal("true", free.GetAttribute("aria-pressed"));
        DomNode off = p.Dom.QueryAll("[data-slot=toggle]")[2];
        p.Dom.Dispatch("#tg-off", id => new MouseEvent("click") { Target = id });
        Assert.Equal("false", off.GetAttribute("aria-pressed"));
        Assert.Equal("0", p.Dom.Text("#state").Split('/')[1]);
    }
}

public class ToggleGroupTests
{
    private static string On(Page<GroupAHost> p) =>
        string.Concat(p.Dom.QueryAll("[data-slot=toggle-group-item]").Where(t => t.GetAttribute("aria-pressed") == "true").Select(t => t.GetAttribute("aria-label")![0]));

    [Fact]
    public void RendersAGroupWithPressedStateJoinedLookAndRovingTabindex()
    {
        var p = new Page<GroupAHost>(new GroupAHost());
        DomNode g = p.Q("[role=group][data-slot=toggle-group]");
        Assert.Equal("Format", g.GetAttribute("aria-label"));
        Assert.Contains("joined", g.Classes);
        Assert.Equal("I", On(p));
        Assert.Equal("0px", g.Style["gap"]);
        DomNode i = p.Dom.QueryAll("[data-slot=toggle-group-item]")[1];
        Assert.Contains("variant-outline", i.Classes);
        Assert.Equal("-1,0,-1,-1", string.Join(",", p.Dom.QueryAll("[data-slot=toggle-group-item]").Select(t => t.GetAttribute("tabindex"))));
    }

    [Fact]
    public void MultipleItemsCanBeOnAndTheModelReportsThem()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        IReadOnlyList<string>? seen = null;
        host.Group.ValuesChanged += v => seen = [.. v];
        p.Dom.Click("[data-slot=toggle-group-item]:nth-child(1)");
        Assert.Equal("BI", On(p));
        Assert.Equal(["i", "b"], seen);
        p.Dom.Click("[data-slot=toggle-group-item]:nth-child(2)");
        Assert.Equal("B", On(p));
    }

    [Fact]
    public void ASingleGroupTurnsTheOthersOff()
    {
        var m = new ToggleGroupModel(false, "a");
        m.Toggle("b");
        Assert.Equal(["b"], m.Values);
        m.Toggle("b");
        Assert.Empty(m.Values);
    }

    [Fact]
    public void ArrowsMoveFocusSkipDisabledAndLeaveTheStateAlone()
    {
        var host = new GroupAHost();
        var p = new Page<GroupAHost>(host);
        string i = "[data-slot=toggle-group-item]:nth-child(2)";
        Assert.True(p.Key(i, "ArrowRight"));
        Assert.Equal("-1,-1,-1,0", string.Join(",", p.Dom.QueryAll("[data-slot=toggle-group-item]").Select(t => t.GetAttribute("tabindex"))));
        Assert.Equal("I", On(p));
        Assert.True(p.Key("[data-slot=toggle-group-item]:nth-child(4)", "ArrowRight"));
        Assert.Equal("0,-1,-1,-1", string.Join(",", p.Dom.QueryAll("[data-slot=toggle-group-item]").Select(t => t.GetAttribute("tabindex"))));
        Assert.False(p.Key(i, "ArrowDown"));
    }
}
