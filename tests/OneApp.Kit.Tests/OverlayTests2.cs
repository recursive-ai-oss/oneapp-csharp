using OneApp.Kit.Gallery;
using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

public class PopoverTests
{
    private static Page<OverlayGallery> Open()
    {
        var page = new Page<OverlayGallery>(new OverlayGallery());
        page.Dom.Click("[data-demo=popover] .trigger button");
        return page;
    }

    [Fact]
    public void OpensOnClickWithFocusInsideAndToggles()
    {
        var page = Open();
        DomNode panel = page.Q("[data-slot=popover-content]");
        Assert.Equal("dialog", panel.GetAttribute("role"));
        Assert.Equal("true", page.Attr("[data-demo=popover] .trigger button", "aria-expanded"));
        Assert.True(DialogTests.IsInside(panel, page.Dom.ActiveElement!));

        page.Dom.Click("[data-demo=popover] .trigger button");
        Assert.Null(page.Dom.Query("[data-slot=popover-content]"));
        Assert.Equal("false", page.Attr("[data-demo=popover] .trigger button", "aria-expanded"));
    }

    [Fact]
    public void EscapeClosesAndReturnsFocusToTheTrigger()
    {
        var page = Open();
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-slot=popover-content]"));
        Assert.True(page.Dom.IsFocused("[data-demo=popover] .trigger button"));
    }

    [Fact]
    public void AClickOutsideClosesIt()
    {
        var page = Open();
        page.Dom.Click("[data-demo=popover] .catcher");
        Assert.Null(page.Dom.Query("[data-slot=popover-content]"));
    }

    [Fact]
    public void TabMovesThroughTheContentWithoutClosing()
    {
        var page = Open();
        // Opening focused the first control Tab reaches; Tab goes on to the next one and the panel stays open.
        Assert.Equal("pw", page.Dom.ActiveElement!.GetAttribute("id"));
        page.Dom.Press("Tab");
        Assert.Equal("pm", page.Dom.ActiveElement!.GetAttribute("id"));
        Assert.NotNull(page.Dom.Query("[data-slot=popover-content]"));
    }

    [Theory]
    [InlineData(OverlaySide.Bottom, OverlayAlign.Center, "side-bottom", "align-center")]
    [InlineData(OverlaySide.Top, OverlayAlign.Start, "side-top", "align-start")]
    public void PlacementIsAClassPair(OverlaySide side, OverlayAlign align, string sideClass, string alignClass)
    {
        var page = new Page<PlacementHost>(new PlacementHost { Side = side, Align = align });
        page.Dom.Click(".trigger button");
        DomNode layer = page.Q(".layer");
        Assert.Contains(sideClass, layer.Classes);
        Assert.Contains(alignClass, layer.Classes);
    }
}

public class MenuTests
{
    private const string Trigger = "[data-demo=dropdown-menu] .trigger button";

    private static Page<OverlayGallery> Closed() => new(new OverlayGallery());

    private static Page<OverlayGallery> Open()
    {
        var page = Closed();
        page.Dom.Click(Trigger);
        return page;
    }

    private static string Focused(Page<OverlayGallery> p) => p.Dom.ActiveElement?.TextContent.Replace("⇧⌘P", "").Replace("⌘B", "").Replace("⌘S", "").Replace("⌘+T", "").Replace("⇧⌘Q", "") ?? "none";

    [Fact]
    public void ClickOpensTheMenuWithItsRolesAndFocusOnTheMenu()
    {
        var page = Open();
        DomNode menu = page.Q("[role=menu]");
        Assert.Equal("vertical", menu.GetAttribute("aria-orientation"));
        Assert.Equal("true", page.Attr(Trigger, "aria-expanded"));
        Assert.Equal("menu", page.Attr(Trigger, "aria-haspopup"));
        Assert.Equal("account-menu", page.Attr(Trigger, "aria-controls"));
        Assert.Equal("account-menu", menu.GetAttribute("id"));
        Assert.True(page.Dom.IsFocused("[role=menu]"));
        Assert.Equal(10, page.Dom.QueryAll("[role=menuitem]").Count);
        Assert.Equal("true", page.Attr("[role=menuitem][aria-disabled]", "aria-disabled"));
    }

    [Fact]
    public void DownArrowOnTheTriggerOpensOnTheFirstItem()
    {
        var page = Closed();
        page.Dom.Focus(Trigger);
        page.Dom.Press("ArrowDown");
        Assert.NotNull(page.Dom.Query("[role=menu]"));
        Assert.Equal("Profile", Focused(page));
    }

    [Fact]
    public void UpArrowOnTheTriggerOpensOnTheLastItem()
    {
        var page = Closed();
        page.Dom.Focus(Trigger);
        page.Dom.Press("ArrowUp");
        Assert.Equal("Log out", Focused(page));
    }

    [Fact]
    public void EnterOnTheTriggerOpensOnTheFirstItem()
    {
        var page = Closed();
        page.Dom.Focus(Trigger);
        page.Dom.Press("Enter");
        Assert.NotNull(page.Dom.Query("[role=menu]"));
        Assert.Equal("Profile", Focused(page));
    }

    [Fact]
    public void ArrowsMoveSkipDisabledItemsAndWrap()
    {
        var page = Closed();
        page.Dom.Focus(Trigger);
        page.Dom.Press("ArrowDown");
        page.Dom.Press("ArrowDown");
        Assert.Equal("Billing", Focused(page));
        page.Dom.Press("ArrowUp");
        Assert.Equal("Profile", Focused(page));
        page.Dom.Press("ArrowUp");
        Assert.Equal("Log out", Focused(page));
        page.Dom.Press("ArrowUp");
        Assert.Equal("Support", Focused(page));
        page.Dom.Press("ArrowUp");
        Assert.Equal("GitHub", Focused(page));
        page.Dom.Press("ArrowDown");
        page.Dom.Press("ArrowDown");
        Assert.Equal("Log out", Focused(page));
        page.Dom.Press("ArrowDown");
        Assert.Equal("Profile", Focused(page));
    }

    [Fact]
    public void HomeAndEndGoToTheFirstAndLastItem()
    {
        var page = Open();
        page.Dom.Press("End");
        Assert.Equal("Log out", Focused(page));
        page.Dom.Press("Home");
        Assert.Equal("Profile", Focused(page));
    }

    [Fact]
    public void TypingJumpsToTheNextItemThatStartsWithTheLetter()
    {
        var page = Open();
        page.Dom.Press("s");
        Assert.Equal("Settings", Focused(page));
        page.Dom.Press("s");
        Assert.Equal("Support", Focused(page));
        page.Dom.Press("s");
        Assert.Equal("Settings", Focused(page));
    }

    [Fact]
    public void TypingTeamsLettersFindsTheMatchingItem()
    {
        var page = Open();
        page.Dom.Press("t");
        Assert.Equal("Team", Focused(page));
        page.Dom.Press("e");
        Assert.Equal("Team", Focused(page));
    }

    [Fact]
    public void EnterRunsTheItemClosesTheMenuAndReturnsFocus()
    {
        var page = Closed();
        page.Dom.Focus(Trigger);
        page.Dom.Press("ArrowDown");
        page.Dom.Press("ArrowDown");
        page.Dom.Press("Enter");
        Assert.Equal("billing", page.Dom.Text("[data-demo=last-action]"));
        Assert.Null(page.Dom.Query("[role=menu]"));
        Assert.True(page.Dom.IsFocused(Trigger));
        Assert.Equal("false", page.Attr(Trigger, "aria-expanded"));
    }

    [Fact]
    public void SpaceAndClickRunAnItemToo()
    {
        var page = Open();
        page.Dom.Press("ArrowDown");
        page.Dom.Press(" ");
        Assert.Equal("profile", page.Dom.Text("[data-demo=last-action]"));

        page = Open();
        page.Dom.Click("[role=menuitem]");
        Assert.Equal("profile", page.Dom.Text("[data-demo=last-action]"));
        Assert.Null(page.Dom.Query("[role=menu]"));
    }

    [Fact]
    public void DisabledItemsDoNothing()
    {
        var page = Open();
        page.Dom.Click("[role=menuitem][aria-disabled]");
        Assert.NotNull(page.Dom.Query("[role=menu]"));
    }

    [Fact]
    public void EscapeAndTabCloseAndReturnFocusToTheTrigger()
    {
        var page = Open();
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[role=menu]"));
        Assert.True(page.Dom.IsFocused(Trigger));

        page = Open();
        page.Dom.Press("Tab");
        Assert.Null(page.Dom.Query("[role=menu]"));
        Assert.True(page.Dom.IsFocused(Trigger));
    }

    [Fact]
    public void AClickOutsideCloses()
    {
        var page = Open();
        page.Dom.Click("[data-demo=dropdown-menu] .catcher");
        Assert.Null(page.Dom.Query("[role=menu]"));
    }

    [Fact]
    public void ItemsAreNotInTheTabOrderButTheMenuIsRovingFocusable()
    {
        var page = Open();
        foreach (DomNode item in page.Dom.QueryAll("[role=menuitem]"))
        {
            Assert.Equal("-1", item.GetAttribute("tabindex"));
        }
    }

    [Fact]
    public void CheckboxItemsToggleAriaCheckedAndStayOpen()
    {
        var page = Closed();
        page.Dom.Click("[data-demo=dropdown-menu-checkbox] .trigger button");
        var items = page.Dom.QueryAll("[role=menuitemcheckbox]");
        Assert.Equal(["true", "false", "true"], items.Select(i => i.GetAttribute("aria-checked")));
        page.Dom.Click("[role=menuitemcheckbox][aria-checked=false]");
        Assert.Equal(["true", "true", "true"], page.Dom.QueryAll("[role=menuitemcheckbox]").Select(i => i.GetAttribute("aria-checked")));
        Assert.NotNull(page.Dom.Query("[role=menu]"));
        page.Dom.Press("Home");
        page.Dom.Press(" ");
        Assert.Equal("false", page.Dom.QueryAll("[role=menuitemcheckbox]")[0].GetAttribute("aria-checked"));
    }

    [Fact]
    public void RadioItemsExposeTheChosenOne()
    {
        var page = Closed();
        page.Dom.Click("[data-demo=dropdown-menu-radio] .trigger button");
        Assert.Equal(["true", "false", "false"], page.Dom.QueryAll("[role=menuitemradio]").Select(i => i.GetAttribute("aria-checked")));
        page.Dom.Click("[role=menuitemradio][aria-checked=false]");
        Assert.Equal(["false", "true", "false"], page.Dom.QueryAll("[role=menuitemradio]").Select(i => i.GetAttribute("aria-checked")));
    }

    [Fact]
    public void TheMenuCanBeOpenedFromCode()
    {
        var page = Closed();
        page.Component.Account.Open = true;
        Assert.NotNull(page.Dom.Query("[role=menu]"));
        page.Component.Account.Open = false;
        Assert.Null(page.Dom.Query("[role=menu]"));
    }
}

public class SelectTests
{
    private const string Trigger = "[data-demo=select] [role=combobox]";

    private static Page<OverlayGallery> Closed() => new(new OverlayGallery());

    private static string? ActiveText(Page<OverlayGallery> p)
    {
        string? id = p.Attr(Trigger, "aria-activedescendant");
        return id is null ? null : p.Dom.Query($"[id={id}]")?.TextContent;
    }

    [Fact]
    public void TriggerIsAComboboxWithAListboxOfOptions()
    {
        var page = Closed();
        DomNode t = page.Q(Trigger);
        Assert.Equal("listbox", t.GetAttribute("aria-haspopup"));
        Assert.Equal("false", t.GetAttribute("aria-expanded"));
        Assert.Equal(page.Q("[role=listbox]").GetAttribute("id"), t.GetAttribute("aria-controls"));
        Assert.NotNull(page.Q("[data-demo=select] .layer").GetAttribute("hidden"));
        Assert.Equal(6, page.Dom.QueryAll("[role=option]").Count);
        Assert.Equal("Select a fruit", page.Dom.Text("[data-slot=select-value]"));
    }

    [Fact]
    public void ArrowKeysOpenOnTheChosenOptionAndKeepFocusOnTheTrigger()
    {
        var page = Closed();
        page.Dom.Focus(Trigger);
        page.Dom.Press("ArrowDown");
        Assert.Equal("true", page.Attr(Trigger, "aria-expanded"));
        Assert.Null(page.Q("[data-demo=select] .layer").GetAttribute("hidden"));
        Assert.Equal("Select a fruit", ActiveText(page));
        Assert.True(page.Dom.IsFocused(Trigger));
    }

    [Fact]
    public void ArrowsHomeEndAndTypeaheadMoveTheCurrentOption()
    {
        var page = Closed();
        page.Dom.Focus(Trigger);
        page.Dom.Press("ArrowDown");
        page.Dom.Press("ArrowDown");
        Assert.Equal("Apple", ActiveText(page));
        page.Dom.Press("End");
        Assert.Equal("Pineapple", ActiveText(page));
        page.Dom.Press("ArrowDown");
        Assert.Equal("Pineapple", ActiveText(page));
        page.Dom.Press("Home");
        Assert.Equal("Select a fruit", ActiveText(page));
        page.Dom.Press("b");
        Assert.Equal("Banana", ActiveText(page));
        page.Dom.Press("b");
        Assert.Equal("Blueberry", ActiveText(page));
    }

    [Fact]
    public void EnterChoosesAndClosesAndEscapeCancels()
    {
        var page = Closed();
        page.Dom.Focus(Trigger);
        page.Dom.Press("ArrowDown");
        page.Dom.Press("ArrowDown");
        page.Dom.Press("ArrowDown");
        page.Dom.Press("Enter");
        Assert.Equal("banana", page.Component.Fruit.Value);
        Assert.Equal("Banana", page.Dom.Text("[data-slot=select-value]"));
        Assert.Equal("false", page.Attr(Trigger, "aria-expanded"));
        Assert.True(page.Dom.IsFocused(Trigger));
        Assert.Contains("Banana", page.Dom.QueryAll("[role=option]").Single(o => o.GetAttribute("aria-selected") == "true").TextContent, StringComparison.Ordinal);

        page.Dom.Press("ArrowDown");
        Assert.Equal("Banana", ActiveText(page));
        page.Dom.Press("ArrowDown");
        page.Dom.Press("Escape");
        Assert.Equal("banana", page.Component.Fruit.Value);
        Assert.Equal("false", page.Attr(Trigger, "aria-expanded"));
    }

    [Fact]
    public void ClickingTheTriggerAndAnOptionChooses()
    {
        var page = Closed();
        page.Dom.Click(Trigger);
        Assert.Equal("true", page.Attr(Trigger, "aria-expanded"));
        page.Dom.Click("[data-value=grapes]");
        Assert.Equal("grapes", page.Component.Fruit.Value);
        Assert.Equal("Grapes", page.Dom.Text("[data-slot=select-value]"));
        Assert.Equal("false", page.Attr(Trigger, "aria-expanded"));
    }

    [Fact]
    public void TypingOnTheClosedControlChoosesTheMatch()
    {
        var page = Closed();
        page.Dom.Focus(Trigger);
        page.Dom.Press("p");
        Assert.Equal("pineapple", page.Component.Fruit.Value);
    }

    [Fact]
    public void TabChoosesTheCurrentOptionAndLetsFocusMoveOn()
    {
        var page = Closed();
        page.Dom.Focus(Trigger);
        page.Dom.Press("ArrowDown");
        page.Dom.Press("ArrowDown");
        page.Dom.Press("Tab");
        Assert.Equal("apple", page.Component.Fruit.Value);
        Assert.Equal("false", page.Attr(Trigger, "aria-expanded"));
    }

    [Fact]
    public void AClickOutsideCloses()
    {
        var page = Closed();
        page.Dom.Click(Trigger);
        page.Dom.Click("[data-demo=select] .catcher");
        Assert.Equal("false", page.Attr(Trigger, "aria-expanded"));
    }

    [Fact]
    public void TheListLinesUpTheChosenOptionWithTheTrigger()
    {
        var page = Closed();
        // Label 24 + padding 4 = the first option starts 28 px down; the trigger is 32 high and an option 28, so the list starts 26 px above.
        Assert.Equal("-26px", page.Q("[data-demo=select] .layer").Style["top"]);
        page.Component.Fruit.Value = "grapes";
        Assert.Equal("-138px", page.Q("[data-demo=select] .layer").Style["top"]);
    }
}

[Collection("Timers")]
public class TooltipTests
{
    private sealed class Manual : IDisposable
    {
        public readonly List<(TimeSpan Delay, Action Run, bool[] Cancelled)> Pending = [];

        public Manual() => KitTimers.Scheduler = (d, a) =>
        {
            var cancelled = new bool[1];
            Pending.Add((d, a, cancelled));
            return new Cancel(cancelled);
        };

        public void RunAll()
        {
            foreach ((TimeSpan _, Action run, bool[] cancelled) in Pending.ToList())
            {
                if (!cancelled[0])
                {
                    run();
                }
            }

            Pending.Clear();
        }

        public void Dispose() => KitTimers.Scheduler = null;

        private sealed class Cancel(bool[] flag) : IDisposable
        {
            public void Dispose() => flag[0] = true;
        }
    }

    private static void Hover(Page<OverlayGallery> p) => p.Dom.Dispatch("[data-demo=tooltip] .tooltip", id => new MouseEvent("mouseenter") { Target = id });

    private static void Leave(Page<OverlayGallery> p) => p.Dom.Dispatch("[data-demo=tooltip] .tooltip", id => new MouseEvent("mouseleave") { Target = id });

    [Fact]
    public void HoverShowsAndLeavingHidesIt()
    {
        var page = new Page<OverlayGallery>(new OverlayGallery());
        Assert.Null(page.Dom.Query("[role=tooltip]"));
        Hover(page);
        DomNode tip = page.Q("[role=tooltip]");
        Assert.Equal("Add to library", tip.TextContent);
        Assert.Equal("tip-add", tip.GetAttribute("id"));
        Assert.Equal("tip-add", page.Attr("[data-demo=tooltip] button", "aria-describedby"));
        Leave(page);
        Assert.Null(page.Dom.Query("[role=tooltip]"));
    }

    [Fact]
    public void FocusShowsAndEscapeHidesItWhileFocusStays()
    {
        var page = new Page<OverlayGallery>(new OverlayGallery());
        page.Dom.Focus("[data-demo=tooltip] button");
        Assert.NotNull(page.Dom.Query("[role=tooltip]"));
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[role=tooltip]"));
        Assert.True(page.Dom.IsFocused("[data-demo=tooltip] button"));
        page.Dom.Blur("[data-demo=tooltip] button");
        page.Dom.Focus("[data-demo=tooltip] button");
        Assert.NotNull(page.Dom.Query("[role=tooltip]"));
    }

    [Fact]
    public void TheDelayHoldsItBackUntilTheTimerFires()
    {
        using var timers = new Manual();
        var page = new Page<TimedHost>(new TimedHost());
        page.Dom.Dispatch(".tooltip", id => new MouseEvent("mouseenter") { Target = id });
        Assert.Null(page.Dom.Query("[role=tooltip]"));
        Assert.Equal(TimeSpan.FromMilliseconds(500), timers.Pending.Single().Delay);
        timers.RunAll();
        Assert.NotNull(page.Dom.Query("[role=tooltip]"));
    }

    [Fact]
    public void LeavingBeforeTheDelayCancelsIt()
    {
        using var timers = new Manual();
        var page = new Page<TimedHost>(new TimedHost());
        page.Dom.Dispatch(".tooltip", id => new MouseEvent("mouseenter") { Target = id });
        page.Dom.Dispatch(".tooltip", id => new MouseEvent("mouseleave") { Target = id });
        timers.RunAll();
        Assert.Null(page.Dom.Query("[role=tooltip]"));
    }
}

[Collection("Timers")]
public class ToastTests
{
    [Fact]
    public void ShowAddsAnAnnouncedMessageAndTheCloseButtonRemovesIt()
    {
        var page = new Page<TimedHost>(new TimedHost());
        DomNode region = page.Q("[role=region]");
        Assert.Equal("polite", region.GetAttribute("aria-live"));
        Assert.Equal("Notifications", region.GetAttribute("aria-label"));

        int id = page.Component.Messages.Show("Event created", "Sunday", ToastVariant.Success);
        Assert.Single(page.Dom.QueryAll("[data-slot=toast]"));
        Assert.Equal("Event created", page.Dom.Text("[data-slot=toast-title]"));
        Assert.Equal("Sunday", page.Dom.Text("[data-slot=toast-description]"));
        Assert.Contains("success", page.Q("[data-slot=toast]").Classes);
        Assert.Equal("status", page.Attr("[data-slot=toast]", "role"));

        page.Dom.Click("[data-slot=toast] button[aria-label=Close]");
        Assert.Empty(page.Dom.QueryAll("[data-slot=toast]"));
        page.Component.Messages.Dismiss(id);
    }

    [Fact]
    public void ActionRunsItsCallbackAndDismisses()
    {
        var page = new Page<TimedHost>(new TimedHost());
        int calls = 0;
        page.Component.Messages.Show("Deleted", actionLabel: "Undo", onAction: () => calls++);
        page.Dom.Click("[data-slot=toast] button");
        Assert.Equal(1, calls);
        Assert.Empty(page.Dom.QueryAll("[data-slot=toast]"));
    }

    [Fact]
    public void MessagesLeaveAfterTheirDurationWhenThereIsAScheduler()
    {
        var pending = new List<(TimeSpan Delay, Action Run)>();
        KitTimers.Scheduler = (d, a) =>
        {
            pending.Add((d, a));
            return new Nop();
        };
        try
        {
            var page = new Page<TimedHost>(new TimedHost());
            page.Component.Messages.Show("One");
            page.Component.Messages.Show("Two", duration: TimeSpan.FromSeconds(10));
            page.Component.Messages.Show("Sticky", duration: Timeout.InfiniteTimeSpan);
            Assert.Equal([ToastModel.DefaultDuration, TimeSpan.FromSeconds(10)], pending.Select(p => p.Delay));
            pending[0].Run();
            Assert.Equal(["Two", "Sticky"], page.Dom.QueryAll("[data-slot=toast-title]").Select(t => t.TextContent));
            pending[1].Run();
            Assert.Equal(["Sticky"], page.Dom.QueryAll("[data-slot=toast-title]").Select(t => t.TextContent));
        }
        finally
        {
            KitTimers.Scheduler = null;
        }
    }

    [Fact]
    public void OnlyTheNewestFewStayVisible()
    {
        var page = new Page<TimedHost>(new TimedHost());
        for (int i = 1; i <= 5; i++)
        {
            page.Component.Messages.Show("m" + i);
        }

        Assert.Equal(["m3", "m4", "m5"], page.Dom.QueryAll("[data-slot=toast-title]").Select(t => t.TextContent));
    }

    [Fact]
    public void TheStaticShowWritesToTheDefaultModelOfAToasterWithoutOne()
    {
        var page = new Page<DefaultToasterHost>(new DefaultToasterHost());
        int id = Toast.Success("Saved");
        Assert.Equal("Saved", page.Dom.Text("[data-slot=toast-title]"));
        Toast.Dismiss(id);
        Assert.Empty(page.Dom.QueryAll("[data-slot=toast]"));
    }

    private sealed class Nop : IDisposable
    {
        public void Dispose()
        {
        }
    }
}

public class PlacementTests
{
    private static readonly OverlayRect View = new(0, 0, 800, 600);

    [Fact]
    public void BottomCentreSitsBelowTheAnchorCentred()
    {
        PlacedOverlay p = Placement.Resolve(new OverlayRect(300, 100, 100, 30), 200, 50, View, OverlaySide.Bottom, OverlayAlign.Center, 4);
        Assert.Equal(new PlacedOverlay(OverlaySide.Bottom, 250, 134), p);
    }

    [Fact]
    public void FlipsToTheOtherSideWhenItDoesNotFitAndThereIsMoreRoom()
    {
        PlacedOverlay p = Placement.Resolve(new OverlayRect(300, 550, 100, 30), 200, 120, View, OverlaySide.Bottom, OverlayAlign.Start, 4);
        Assert.Equal(OverlaySide.Top, p.Side);
        Assert.Equal(550 - 4 - 120, p.Y);
    }

    [Fact]
    public void StaysOnTheRequestedSideWhenTheOtherHasLessRoom()
    {
        PlacedOverlay p = Placement.Resolve(new OverlayRect(300, 20, 100, 30), 200, 560, View, OverlaySide.Top, OverlayAlign.Start, 0);
        Assert.Equal(OverlaySide.Bottom, p.Side);
        PlacedOverlay q = Placement.Resolve(new OverlayRect(300, 300, 100, 30), 200, 590, View, OverlaySide.Bottom, OverlayAlign.Start, 0);
        Assert.Equal(OverlaySide.Top, q.Side);
    }

    [Fact]
    public void ShiftsAlongTheEdgeToStayInsideWithPadding()
    {
        PlacedOverlay right = Placement.Resolve(new OverlayRect(750, 100, 40, 30), 200, 50, View, OverlaySide.Bottom, OverlayAlign.Start, 0, 8);
        Assert.Equal(800 - 8 - 200, right.X);
        PlacedOverlay left = Placement.Resolve(new OverlayRect(2, 100, 40, 30), 200, 50, View, OverlaySide.Bottom, OverlayAlign.Center, 0, 8);
        Assert.Equal(8, left.X);
    }

    [Fact]
    public void SideAndEndAlignmentWork()
    {
        PlacedOverlay p = Placement.Resolve(new OverlayRect(300, 200, 100, 40), 150, 60, View, OverlaySide.Right, OverlayAlign.End, 6);
        Assert.Equal(new PlacedOverlay(OverlaySide.Right, 406, 180), p);
    }

    [Fact]
    public void ALayerLargerThanTheViewportKeepsItsStartEdgeVisible()
    {
        PlacedOverlay p = Placement.Resolve(new OverlayRect(300, 100, 100, 30), 1000, 50, View, OverlaySide.Bottom, OverlayAlign.Center, 0, 8);
        Assert.Equal(8, p.X);
    }

    [Fact]
    public void NegativeOrNonFiniteSizesThrow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Placement.Resolve(new OverlayRect(0, 0, 10, 10), -1, 5, View, OverlaySide.Bottom, OverlayAlign.Start));
        Assert.Throws<ArgumentOutOfRangeException>(() => Placement.Resolve(new OverlayRect(0, 0, 10, 10), 5, double.NaN, View, OverlaySide.Bottom, OverlayAlign.Start));
    }
}
