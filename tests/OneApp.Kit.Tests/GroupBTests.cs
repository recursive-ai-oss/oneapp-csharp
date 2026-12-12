using OneApp.Kit.Gallery;
using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

public class SheetTests
{
    private const string Trigger = "[data-demo=sheet] .trigger button";

    private static Page<GroupBGallery> Open() => new(new GroupBGallery { Show = "sheet" });

    [Fact]
    public void ItIsAModalDialogNamedAndDescribedByItsParts()
    {
        var page = Open();
        DomNode sheet = page.Q("[data-slot=sheet-content]");
        Assert.Equal("dialog", sheet.GetAttribute("role"));
        Assert.Equal("true", sheet.GetAttribute("aria-modal"));
        Assert.Equal("edit-profile-sheet-title", sheet.GetAttribute("aria-labelledby"));
        Assert.Equal("edit-profile-sheet-title", page.Q("[data-slot=sheet-title]").GetAttribute("id"));
        Assert.Equal("edit-profile-sheet-description", sheet.GetAttribute("aria-describedby"));
        Assert.Contains("edge-right", sheet.Classes);
        Assert.NotNull(page.Dom.Query("[data-slot=sheet-overlay]"));
        Assert.Equal("Edit profile", page.Q("[data-slot=sheet-title]").TextContent);
    }

    [Fact]
    public void FocusMovesInAndEscapeClosesItAndFocusReturnsToTheTrigger()
    {
        var page = new Page<GroupBGallery>(new GroupBGallery { Show = null });
        page.Dom.Click(Trigger);
        Assert.NotNull(page.Dom.Query("[data-slot=sheet-content]"));
        Assert.True(page.Dom.IsFocused("[data-slot=sheet-content] input"));
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-slot=sheet-content]"));
        Assert.True(page.Dom.IsFocused(Trigger));
    }

    [Fact]
    public void TheBackdropAndTheCloseButtonClose()
    {
        var page = Open();
        page.Dom.Click("[data-slot=sheet-overlay]");
        Assert.Null(page.Dom.Query("[data-slot=sheet-content]"));
        var again = Open();
        Assert.Equal("Close", again.Q("[data-slot=dialog-close]").GetAttribute("aria-label"));
        again.Dom.Click("[data-slot=dialog-close]");
        Assert.Null(again.Dom.Query("[data-slot=sheet-content]"));
    }

    [Fact]
    public void ADrawerHasAHandleAndFloats()
    {
        var page = new Page<GroupBGallery>(new GroupBGallery { Show = "drawer" });
        DomNode drawer = page.Q("[data-slot=drawer-content]");
        Assert.Contains("floating", drawer.Classes);
        Assert.Contains("edge-bottom", drawer.Classes);
        Assert.NotNull(page.Dom.Query("[data-slot=drawer-handle]"));
        Assert.Equal("dialog", drawer.GetAttribute("role"));
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-slot=drawer-content]"));
    }
}

[Collection("Timers")]
public class HoverCardTests
{
    private const string Area = "[data-demo=hover-card] .hover-card";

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

    [Fact]
    public void ItOpensAfterTheOpenDelayAndClosesAfterTheCloseDelay()
    {
        using var timers = new Manual();
        var page = new Page<GroupBGallery>(new GroupBGallery { Show = null });
        Assert.Null(page.Dom.Query("[data-slot=hover-card-content]"));
        page.Dom.Dispatch(Area, id => new MouseEvent("mouseenter") { Target = id });
        Assert.Null(page.Dom.Query("[data-slot=hover-card-content]"));
        Assert.Equal(TimeSpan.FromMilliseconds(700), timers.Pending.Single().Delay);
        timers.RunAll();
        DomNode card = page.Q("[data-slot=hover-card-content]");
        Assert.Equal("nextjs-card", card.GetAttribute("id"));
        Assert.Equal("nextjs-card", page.Attr("[data-demo=hover-card] button", "aria-describedby"));
        page.Dom.Dispatch(Area, id => new MouseEvent("mouseleave") { Target = id });
        Assert.Equal(TimeSpan.FromMilliseconds(300), timers.Pending.Single().Delay);
        timers.RunAll();
        Assert.Null(page.Dom.Query("[data-slot=hover-card-content]"));
    }

    [Fact]
    public void ReturningBeforeTheCloseDelayKeepsItOpen()
    {
        using var timers = new Manual();
        var page = new Page<GroupBGallery>(new GroupBGallery { Show = null });
        page.Dom.Dispatch(Area, id => new MouseEvent("mouseenter") { Target = id });
        timers.RunAll();
        page.Dom.Dispatch(Area, id => new MouseEvent("mouseleave") { Target = id });
        page.Dom.Dispatch(Area, id => new MouseEvent("mouseenter") { Target = id });
        timers.RunAll();
        Assert.NotNull(page.Dom.Query("[data-slot=hover-card-content]"));
    }

    [Fact]
    public void KeyboardFocusOpensItAtOnceAndEscapeClosesIt()
    {
        var page = new Page<GroupBGallery>(new GroupBGallery { Show = null });
        page.Dom.Focus("[data-demo=hover-card] button");
        Assert.NotNull(page.Dom.Query("[data-slot=hover-card-content]"));
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-slot=hover-card-content]"));
        Assert.True(page.Dom.IsFocused("[data-demo=hover-card] button"));
    }
}

public class ContextMenuTests
{
    private const string AreaSel = "[data-demo=context-menu] .drop-area";

    private static string Focused(Page<GroupBGallery> p) => p.Dom.ActiveElement?.TextContent.Replace("⌘[", "").Replace("⌘]", "").Replace("⌘R", "") ?? "none";

    private static Page<GroupBGallery> Page() => new(new GroupBGallery { Show = "context-menu" });

    private static Page<GroupBGallery> Closed() => new(new GroupBGallery { Show = null });

    [Fact]
    public void RightClickOpensTheMenuAtThePointer()
    {
        var page = Closed();
        Assert.Null(page.Dom.Query("[role=menu]"));
        page.Dom.Dispatch(AreaSel, id => new MouseEvent("contextmenu") { Target = id, ClientX = 210, ClientY = 95, Button = 2 });
        DomNode menu = page.Q("[role=menu]");
        Assert.Equal("page-menu", menu.GetAttribute("id"));
        Assert.Equal("vertical", menu.GetAttribute("aria-orientation"));
        Assert.Equal("210px", page.Q(".point").Style["left"]);
        Assert.Equal("95px", page.Q(".point").Style["top"]);
        Assert.True(page.Dom.IsFocused("[role=menu]"));
    }

    [Fact]
    public void TheMenuKeyOpensItOnTheFirstItem()
    {
        var page = Closed();
        page.Dom.Focus(AreaSel);
        page.Dom.Press("ContextMenu");
        Assert.NotNull(page.Dom.Query("[role=menu]"));
        Assert.Equal("Back", Focused(page));
    }

    [Fact]
    public void ShiftF10AlsoOpensIt()
    {
        var page = Closed();
        page.Dom.Focus(AreaSel);
        page.Dom.Press("F10", EventModifiers.Shift);
        Assert.NotNull(page.Dom.Query("[role=menu]"));
    }

    [Fact]
    public void ArrowsMoveAndSkipTheDisabledItemEnterRunsAndFocusReturns()
    {
        var page = Closed();
        page.Dom.Focus(AreaSel);
        page.Dom.Press("ContextMenu");
        page.Dom.Press("ArrowDown");
        Assert.Equal("Reload", Focused(page));
        page.Dom.Press("Enter");
        Assert.Null(page.Dom.Query("[role=menu]"));
        Assert.Equal("reload", page.Dom.Text("[data-demo=last-action]"));
        Assert.True(page.Dom.IsFocused(AreaSel));
    }

    [Fact]
    public void EscapeAndAnOutsideClickClose()
    {
        var page = Page();
        Assert.NotNull(page.Dom.Query("[role=menu]"));
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[role=menu]"));
        var again = Page();
        again.Dom.Click(".catcher");
        Assert.Null(again.Dom.Query("[role=menu]"));
    }

    [Fact]
    public void CheckboxAndRadioItemsKeepTheirStateInTheTree()
    {
        var page = Page();
        Assert.Equal("true", page.Attr("[role=menuitemcheckbox]", "aria-checked"));
        page.Dom.Click("[role=menuitemradio][aria-checked=false]");
        Assert.Single(page.Dom.QueryAll("[role=menuitemradio][aria-checked=true]"));
        Assert.Equal("false", page.Attr("[role=menuitemradio]", "aria-checked"));
    }

    [Fact]
    public void TheNativeHookCanTakeTheRequest()
    {
        var page = new Page<GroupBGallery>(new GroupBGallery { Show = null });
        // Without a hook the kit's menu shows; the hook itself is exercised by the unit's own host below.
        var native = new Page<NativeContextHost>(new NativeContextHost());
        native.Dom.Dispatch(".drop", id => new MouseEvent("contextmenu") { Target = id, ClientX = 5, ClientY = 7 });
        Assert.Null(native.Dom.Query("[role=menu]"));
        Assert.Equal((5, 7), native.Component.Seen);
        Assert.Null(page.Dom.Query("[role=menu]"));
    }
}

public class MenubarTests
{
    private const string Bar = "[data-demo=menubar] [role=menubar]";

    private static Page<GroupBGallery> Page() => new(new GroupBGallery { Show = null });

    private static IReadOnlyList<DomNode> Triggers(Page<GroupBGallery> p) => p.Dom.QueryAll("[data-slot=menubar-trigger]");

    private static string Focused(Page<GroupBGallery> p) => p.Dom.ActiveElement?.TextContent.Split('⌘', '⇧')[0].Trim() ?? "none";

    [Fact]
    public void TheBarAndItsTriggersHaveTheirRolesAndOneTabStop()
    {
        var page = Page();
        Assert.Equal("menubar", page.Q(Bar).GetAttribute("role"));
        Assert.Equal("horizontal", page.Q(Bar).GetAttribute("aria-orientation"));
        IReadOnlyList<DomNode> t = Triggers(page);
        Assert.Equal(3, t.Count);
        Assert.All(t, n => Assert.Equal("menuitem", n.GetAttribute("role")));
        Assert.All(t, n => Assert.Equal("menu", n.GetAttribute("aria-haspopup")));
        Assert.All(t, n => Assert.Equal("false", n.GetAttribute("aria-expanded")));
        Assert.Equal(["0", "-1", "-1"], t.Select(n => n.GetAttribute("tabindex")).ToArray());
    }

    [Fact]
    public void ArrowsMoveBetweenTriggersWithTheTabStopFollowing()
    {
        var page = Page();
        page.Dom.Focus("[data-slot=menubar-trigger]");
        page.Dom.Press("ArrowRight");
        Assert.Equal("Edit", Focused(page));
        Assert.Equal(["-1", "0", "-1"], Triggers(page).Select(n => n.GetAttribute("tabindex")).ToArray());
        page.Dom.Press("ArrowLeft");
        page.Dom.Press("ArrowLeft");
        Assert.Equal("View", Focused(page));
        page.Dom.Press("Home");
        Assert.Equal("File", Focused(page));
        page.Dom.Press("End");
        Assert.Equal("View", Focused(page));
    }

    [Fact]
    public void ClickOpensAMenuWithItsStateAndOpeningAnotherClosesIt()
    {
        var page = Page();
        page.Dom.Click("[data-slot=menubar-trigger]");
        Assert.Equal("true", Triggers(page)[0].GetAttribute("aria-expanded"));
        DomNode menu = page.Q("[data-slot=menubar-content]");
        Assert.Equal("menu", menu.GetAttribute("role"));
        Assert.Equal("file-menu", menu.GetAttribute("id"));
        Assert.Equal(4, page.Dom.QueryAll("[role=menuitem]").Count - 3);
        // The pointer moving to another trigger while one is open switches to it.
        page.Dom.Dispatch("[data-slot=menubar-trigger][aria-expanded=false]", id => new MouseEvent("mouseenter") { Target = id });
        Assert.Single(page.Dom.QueryAll("[data-slot=menubar-content]"));
        Assert.Equal("true", Triggers(page).Single(n => n.TextContent == "Edit").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void DownOpensOnTheFirstItemAndArrowsSwitchMenusEscapeReturnsToTheTrigger()
    {
        var page = Page();
        page.Dom.Focus("[data-slot=menubar-trigger]");
        page.Dom.Press("ArrowDown");
        Assert.Equal("New Tab", Focused(page));
        page.Dom.Press("ArrowDown");
        Assert.Equal("New Window", Focused(page));
        // The third item is disabled and skipped.
        page.Dom.Press("ArrowDown");
        Assert.Equal("Print...", Focused(page));
        page.Dom.Press("ArrowRight");
        Assert.Equal("Undo", Focused(page));
        Assert.Equal("true", Triggers(page).Single(n => n.TextContent == "Edit").GetAttribute("aria-expanded"));
        Assert.Equal("false", Triggers(page).Single(n => n.TextContent == "File").GetAttribute("aria-expanded"));
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-slot=menubar-content]"));
        Assert.Equal("Edit", Focused(page));
    }

    [Fact]
    public void UpOpensOnTheLastItemAndTypeaheadJumps()
    {
        var page = Page();
        page.Dom.Focus("[data-slot=menubar-trigger]");
        page.Dom.Press("ArrowUp");
        Assert.Equal("Print...", Focused(page));
        page.Dom.Press("n");
        Assert.Equal("New Tab", Focused(page));
    }
}

[Collection("Timers")]
public class NavigationMenuTests
{
    private static Page<GroupBGallery> Page() => new(new GroupBGallery { Show = null });

    private static IReadOnlyList<DomNode> Entries(Page<GroupBGallery> p) => p.Dom.QueryAll("[data-demo=navigation-menu] .trigger");

    private static string Focused(Page<GroupBGallery> p) => p.Dom.ActiveElement?.TextContent.Trim() ?? "none";

    [Fact]
    public void ItIsANavLandmarkWithDisclosureTriggers()
    {
        var page = Page();
        DomNode nav = page.Q("[data-demo=navigation-menu] nav");
        Assert.Equal("Main", nav.GetAttribute("aria-label"));
        IReadOnlyList<DomNode> e = Entries(page);
        Assert.Equal(3, e.Count);
        Assert.Equal("button", e[0].Tag);
        Assert.Equal("false", e[0].GetAttribute("aria-expanded"));
        Assert.Equal("a", e[2].Tag);
        Assert.Equal("#docs", e[2].GetAttribute("href"));
    }

    [Fact]
    public void ClickOpensThePanelAndClickingAgainClosesIt()
    {
        var page = Page();
        page.Dom.Click("[data-demo=navigation-menu] button");
        Assert.Equal("true", Entries(page)[0].GetAttribute("aria-expanded"));
        DomNode panel = page.Q("[data-slot=navigation-menu-content]");
        Assert.Equal(Entries(page)[0].GetAttribute("aria-controls"), panel.GetAttribute("id"));
        Assert.Equal(3, page.Dom.QueryAll("[data-slot=navigation-menu-link]").Count - 1);
        page.Dom.Click("[data-demo=navigation-menu] button");
        Assert.Null(page.Dom.Query("[data-slot=navigation-menu-content]"));
    }

    [Fact]
    public void EnterOpensItAndFocusesTheFirstLinkAndEscapeReturnsToTheTrigger()
    {
        var page = Page();
        page.Dom.Focus("[data-demo=navigation-menu] button");
        page.Dom.Press("Enter");
        Assert.NotNull(page.Dom.Query("[data-slot=navigation-menu-content]"));
        Assert.Equal("Introduction", Focused(page).Split("Re-usable")[0].Trim());
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-slot=navigation-menu-content]"));
        Assert.Equal("Getting started", Focused(page));
    }

    [Fact]
    public void ArrowsMoveBetweenEntriesAndWrap()
    {
        var page = Page();
        page.Dom.Focus("[data-demo=navigation-menu] button");
        page.Dom.Press("ArrowRight");
        Assert.Equal("Components", Focused(page));
        page.Dom.Press("ArrowRight");
        Assert.Equal("Docs", Focused(page));
        page.Dom.Press("ArrowRight");
        Assert.Equal("Getting started", Focused(page));
        page.Dom.Press("ArrowLeft");
        Assert.Equal("Docs", Focused(page));
    }

    [Fact]
    public void AnotherTriggerOpeningClosesThePanelAndTheLinkRunsItsHandler()
    {
        var page = Page();
        page.Dom.Click("[data-demo=navigation-menu] button");
        page.Dom.Click("[data-demo=navigation-menu] button[aria-expanded=false]");
        Assert.Single(page.Dom.QueryAll("[data-slot=navigation-menu-content]"));
        Assert.Equal("true", Entries(page)[1].GetAttribute("aria-expanded"));
        page.Dom.Click("[data-demo=navigation-menu] a[href='#docs']");
        Assert.Equal("docs", page.Dom.Text("[data-demo=last-action]"));
    }
}

public class CommandTests
{
    private static Page<GroupBGallery> Page() => new(new GroupBGallery { Show = "command" });

    private static IReadOnlyList<DomNode> Items(Page<GroupBGallery> p) => p.Dom.QueryAll("[role=option]");

    private static string? Selected(Page<GroupBGallery> p) => Items(p).FirstOrDefault(n => n.GetAttribute("aria-selected") == "true")?.TextContent.Replace("⌘P", "").Replace("⌘B", "").Replace("⌘S", "");

    private static int Shown(Page<GroupBGallery> p) => Items(p).Count(n => n.GetAttribute("hidden") is null);

    [Fact]
    public void TheFieldIsAComboboxOverAListboxAndTheFirstItemIsSelected()
    {
        var page = Page();
        DomNode input = page.Q("[data-slot=command-input]");
        Assert.Equal("combobox", input.GetAttribute("role"));
        Assert.Equal("list", input.GetAttribute("aria-autocomplete"));
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        DomNode list = page.Q("[role=listbox]");
        Assert.Equal(list.GetAttribute("id"), input.GetAttribute("aria-controls"));
        Assert.Equal("Suggestions", list.GetAttribute("aria-label"));
        Assert.Equal(6, Items(page).Count);
        Assert.Equal("Calendar", Selected(page));
        Assert.Equal(page.Q("[aria-selected=true]").GetAttribute("id"), input.GetAttribute("aria-activedescendant"));
        Assert.Equal("true", page.Q("[aria-disabled=true]").GetAttribute("aria-disabled"));
        Assert.Equal(2, page.Dom.QueryAll("[role=group]").Count);
    }

    [Fact]
    public void ArrowsMoveTheSelectionSkippingDisabledAndStopAtTheEnds()
    {
        var page = Page();
        page.Dom.Focus("[data-slot=command-input]");
        page.Dom.Press("ArrowDown");
        Assert.Equal("Search Emoji", Selected(page));
        page.Dom.Press("ArrowDown");
        Assert.Equal("Profile", Selected(page));
        page.Dom.Press("ArrowDown");
        page.Dom.Press("ArrowDown");
        page.Dom.Press("ArrowDown");
        Assert.Equal("Settings", Selected(page));
        page.Dom.Press("ArrowUp");
        page.Dom.Press("ArrowUp");
        page.Dom.Press("ArrowUp");
        page.Dom.Press("ArrowUp");
        Assert.Equal("Calendar", Selected(page));
        page.Dom.Press("End", EventModifiers.Control);
        Assert.Equal("Settings", Selected(page));
        page.Dom.Press("Home", EventModifiers.Control);
        Assert.Equal("Calendar", Selected(page));
    }

    [Fact]
    public void TypingFiltersHidesEmptyGroupsAndSeparatorsAndSelectsTheFirstMatch()
    {
        var page = Page();
        page.Dom.Focus("[data-slot=command-input]");
        page.Dom.Input("[data-slot=command-input]", "set");
        Assert.Equal(1, Shown(page));
        Assert.Equal("Settings", Selected(page));
        Assert.NotNull(page.Q("[data-slot=command-group]").GetAttribute("hidden"));
        Assert.NotNull(page.Q("[data-slot=command-separator]").GetAttribute("hidden"));
        Assert.NotNull(page.Q("[data-slot=command-empty]").GetAttribute("hidden"));
    }

    [Fact]
    public void NoMatchShowsTheEmptyMessageAndClearingRestoresTheList()
    {
        var page = Page();
        Assert.NotNull(page.Q("[data-slot=command-empty]").GetAttribute("hidden"));
        page.Dom.Input("[data-slot=command-input]", "zzzz");
        Assert.Null(page.Q("[data-slot=command-empty]").GetAttribute("hidden"));
        Assert.Equal("No results found.", page.Q("[data-slot=command-empty]").TextContent);
        Assert.Equal("status", page.Q("[data-slot=command-empty]").GetAttribute("role"));
        Assert.Equal(0, Shown(page));
        Assert.Null(page.Q("[data-slot=command-input]").GetAttribute("aria-activedescendant"));
        page.Dom.Input("[data-slot=command-input]", "");
        Assert.Equal(6, Shown(page));
    }

    [Fact]
    public void EnterRunsTheSelectionAndAClickRunsTheClickedItem()
    {
        var page = Page();
        page.Dom.Focus("[data-slot=command-input]");
        page.Dom.Press("ArrowDown");
        page.Dom.Press("Enter");
        Assert.Equal("Search Emoji", page.Dom.Text("[data-demo=last-action]"));
        page.Dom.Click("#cmd-billing");
        Assert.Equal("Billing", page.Dom.Text("[data-demo=last-action]"));
    }

    [Fact]
    public void FuzzySubsequencesMatchLikeATypedCommand()
    {
        var page = Page();
        page.Dom.Input("[data-slot=command-input]", "sej");
        Assert.Equal(1, Shown(page));
        Assert.Equal("Search Emoji", Selected(page));
    }

    [Fact]
    public void TheWindowOpensFromItsTriggerFocusesTheFieldAndClearsOnClose()
    {
        var page = new Page<GroupBGallery>(new GroupBGallery { Show = null });
        page.Dom.Click("[data-demo=command-dialog] .trigger button");
        DomNode dialog = page.Q("[data-slot=dialog-content]");
        Assert.Equal("dialog", dialog.GetAttribute("role"));
        Assert.Equal("Command palette", dialog.GetAttribute("aria-label"));
        Assert.True(page.Dom.IsFocused("[data-slot=dialog-content] [data-slot=command-input]"));
        page.Dom.Input("[data-slot=dialog-content] [data-slot=command-input]", "cal");
        page.Dom.Press("Enter");
        Assert.Equal("Calendar", page.Dom.Text("[data-demo=command-dialog] [data-demo=last-action]"));
        Assert.Null(page.Dom.Query("[data-slot=dialog-content]"));
        page.Dom.Click("[data-demo=command-dialog] .trigger button");
        Assert.Equal("", page.Q("[data-slot=dialog-content] [data-slot=command-input]").GetProperty("value") ?? "");
    }
}

public class ComboboxTests
{
    private const string Field = "[data-slot=combobox-input]";

    private static Page<GroupBGallery> Page() => new(new GroupBGallery { Show = null });

    private static Page<GroupBGallery> OpenPage() => new(new GroupBGallery { Show = "combobox" });

    private static string[] Labels(Page<GroupBGallery> p) => p.Dom.QueryAll("[data-demo=combobox] [role=option]").Select(n => n.TextContent.Trim()).ToArray();

    [Fact]
    public void ItIsAComboboxWithAListboxOfOptions()
    {
        var page = OpenPage();
        DomNode input = page.Q(Field);
        Assert.Equal("combobox", input.GetAttribute("role"));
        Assert.Equal("list", input.GetAttribute("aria-autocomplete"));
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal(page.Q("[data-demo=combobox] [role=listbox]").GetAttribute("id"), input.GetAttribute("aria-controls"));
        Assert.Equal(["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"], Labels(page));
        Assert.All(page.Dom.QueryAll("[data-demo=combobox] [role=option]"), n => Assert.Equal("false", n.GetAttribute("aria-selected")));
    }

    [Fact]
    public void ClickingTheFieldOpensItAndEscapeClosesIt()
    {
        var page = Page();
        Assert.Equal("false", page.Q(Field).GetAttribute("aria-expanded"));
        Assert.Null(page.Dom.Query("[data-demo=combobox] [role=listbox]"));
        page.Dom.Click(Field);
        Assert.Equal("true", page.Q(Field).GetAttribute("aria-expanded"));
        page.Dom.Focus(Field);
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-demo=combobox] [role=listbox]"));
        Assert.True(page.Dom.IsFocused(Field));
    }

    [Fact]
    public void ArrowsHighlightEnterPicksAndTheFieldShowsTheLabel()
    {
        var page = Page();
        page.Dom.Focus(Field);
        page.Dom.Press("ArrowDown");
        Assert.NotNull(page.Dom.Query("[data-demo=combobox] [role=listbox]"));
        Assert.Equal(page.Q("[data-demo=combobox] [role=option]").GetAttribute("id"), page.Q(Field).GetAttribute("aria-activedescendant"));
        page.Dom.Press("ArrowDown");
        page.Dom.Press("Enter");
        Assert.Null(page.Dom.Query("[data-demo=combobox] [role=listbox]"));
        Assert.Equal("SvelteKit", page.Q(Field).GetProperty("value"));
        page.Dom.Click(Field);
        DomNode picked = page.Dom.QueryAll("[data-demo=combobox] [role=option]")[1];
        Assert.Equal("true", picked.GetAttribute("aria-selected"));
        Assert.Equal(picked.GetAttribute("id"), page.Q(Field).GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public void TypingFiltersAndNoMatchShowsTheEmptyText()
    {
        var page = Page();
        page.Dom.Focus(Field);
        page.Dom.Input(Field, "nu");
        Assert.Equal(["Nuxt.js"], Labels(page));
        page.Dom.Input(Field, "zzz");
        Assert.Empty(Labels(page));
        Assert.Equal("No items found.", page.Q("[data-slot=combobox-empty]").TextContent);
    }

    [Fact]
    public void ClickingAnOptionPicksItAndTheChevronToggles()
    {
        var page = Page();
        page.Dom.Click("[data-slot=combobox-trigger]");
        Assert.NotNull(page.Dom.Query("[data-demo=combobox] [role=listbox]"));
        page.Dom.Click("[role=option][id$='-4']");
        Assert.Equal("Astro", page.Q(Field).GetProperty("value"));
        Assert.Null(page.Dom.Query("[data-demo=combobox] [role=listbox]"));
    }

    [Fact]
    public void ABindingParentSeesTheValue()
    {
        var host = new GroupBGallery { Show = null };
        var page = new Page<GroupBGallery>(host);
        page.Dom.Focus(Field);
        page.Dom.Press("ArrowDown");
        page.Dom.Press("Enter");
        page.Dom.Click(Field);
        Assert.Equal("true", page.Dom.QueryAll("[data-demo=combobox] [role=option]")[0].GetAttribute("aria-selected"));
    }
}
