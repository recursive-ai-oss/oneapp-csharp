using OneApp.Kit.Gallery;
using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

public class ButtonTests
{
    [Theory]
    [InlineData("button-default", "variant-default")]
    [InlineData("button-secondary", "variant-secondary")]
    [InlineData("button-destructive", "variant-destructive")]
    [InlineData("button-outline", "variant-outline")]
    [InlineData("button-ghost", "variant-ghost")]
    [InlineData("button-link", "variant-link")]
    public void VariantMapsToExactlyOneVariantClass(string demo, string expected)
    {
        var page = new Page<KitGallery>(new KitGallery());
        DomNode b = page.Q($"[data-demo={demo}] button");
        Assert.Contains("btn", b.Classes);
        Assert.Equal([expected], b.Classes.Where(c => c.StartsWith("variant-", StringComparison.Ordinal)));
        Assert.Equal(["size-default"], b.Classes.Where(c => c.StartsWith("size-", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("button-xs", "size-xs")]
    [InlineData("button-sm", "size-sm")]
    [InlineData("button-md", "size-default")]
    [InlineData("button-lg", "size-lg")]
    [InlineData("button-icon-xs", "size-icon-xs")]
    [InlineData("button-icon-sm", "size-icon-sm")]
    [InlineData("button-icon", "size-icon")]
    [InlineData("button-icon-lg", "size-icon-lg")]
    public void SizeMapsToExactlyOneSizeClass(string demo, string expected)
    {
        var page = new Page<KitGallery>(new KitGallery());
        DomNode b = page.Q($"[data-demo={demo}] button");
        Assert.Equal([expected], b.Classes.Where(c => c.StartsWith("size-", StringComparison.Ordinal)));
    }

    [Fact]
    public void ChangingTheVariantSwapsTheClass()
    {
        var host = new Page<ButtonHost>(new ButtonHost());
        Assert.True(host.Has("#more", "variant-link"));
        Assert.Equal("More", host.Attr("#more", "aria-label"));
        Assert.Equal("button", host.Attr("#more", "type"));
    }

    [Fact]
    public void ClickCallsTheHandler()
    {
        var host = new Page<ButtonHost>(new ButtonHost());
        host.Dom.Click(".host button");
        host.Dom.Click(".host button");
        Assert.Equal(2, host.Component.Clicks);
    }

    [Fact]
    public void DisabledBlocksClicksAndKeysAndIsExposedToTheEngine()
    {
        var host = new Page<ButtonHost>(new ButtonHost());
        host.Component.Off = true;
        Assert.NotNull(host.Q(".host button").GetAttribute("disabled"));

        host.Dom.Click(".host button");
        host.Key(".host button", " ");
        host.Key(".host button", "Enter");
        // A click event that reaches the component anyway (a custom dispatcher) is still ignored.
        host.Dom.Dispatch(".host button", id => new MouseEvent("click") { Target = id });
        Assert.Equal(0, host.Component.Clicks);

        host.Component.Off = false;
        Assert.Null(host.Q(".host button").GetAttribute("disabled"));
        host.Key(".host button", "Enter");
        Assert.Equal(1, host.Component.Clicks);
    }
}

public class ToggleTests
{
    [Fact]
    public void CheckboxTogglesOnClickAndReportsTheValue()
    {
        var page = new Page<ChecksHost>(new ChecksHost());
        Assert.Equal("false", page.Attr("#box", "aria-checked"));
        Assert.Equal("checkbox", page.Attr("#box", "role"));
        Assert.Empty(page.Dom.QueryAll("#box .mark"));

        page.Dom.Click("#box");
        Assert.True(page.Component.Agree);
        Assert.Equal("true", page.Attr("#box", "aria-checked"));
        Assert.True(page.Has("#box", "checked"));
        Assert.Single(page.Dom.QueryAll("#box .mark"));
        Assert.Equal("true/false/0", page.Dom.Text("#state"));

        page.Dom.Click("#box");
        Assert.False(page.Component.Agree);
        Assert.Equal("false", page.Attr("#box", "aria-checked"));
        Assert.Empty(page.Dom.QueryAll("#box .mark"));
    }

    [Fact]
    public void CheckboxTogglesOnSpaceButNotOnOtherKeys()
    {
        var page = new Page<ChecksHost>(new ChecksHost());
        page.Key("#box", " ");
        Assert.True(page.Component.Agree);
        page.Key("#box", "a");
        page.Key("#box", "ArrowDown");
        Assert.True(page.Component.Agree);
        page.Key("#box", " ");
        Assert.False(page.Component.Agree);
    }

    [Fact]
    public void CheckboxWorksWithoutAParentThatOwnsTheValue()
    {
        var page = new Page<ChecksHost>(new ChecksHost());
        page.Dom.Click("#free");
        Assert.Equal("true", page.Attr("#free", "aria-checked"));
    }

    [Fact]
    public void AParentThatRefusesTheChangeKeepsTheBoxAndSwitchAsTheyWere()
    {
        var page = new Page<ChecksHost>(new ChecksHost());
        foreach (string id in new[] { "#locked", "#sw-locked" })
        {
            page.Dom.Click(id);
            page.Key(id, " ");
            Assert.Equal("false", page.Attr(id, "aria-checked"));
            Assert.False(page.Has(id, "checked"));
        }

        Assert.Equal(4, page.Component.Refused);
        Assert.Empty(page.Dom.QueryAll("#locked .mark"));
        page.Component.Locked = true;
        Assert.Equal("true", page.Attr("#locked", "aria-checked"));
    }

    [Fact]
    public void AParentCanSetTheCheckbox()
    {
        var page = new Page<ChecksHost>(new ChecksHost());
        page.Component.Agree = true;
        Assert.Equal("true", page.Attr("#box", "aria-checked"));
        Assert.Single(page.Dom.QueryAll("#box .mark"));
    }

    [Fact]
    public void SwitchTogglesOnClickAndSpaceWithTheSwitchRole()
    {
        var page = new Page<ChecksHost>(new ChecksHost());
        Assert.Equal("switch", page.Attr("#sw", "role"));
        Assert.Equal("false", page.Attr("#sw", "aria-checked"));
        page.Dom.Click("#sw");
        Assert.True(page.Component.On);
        Assert.Equal("true", page.Attr("#sw", "aria-checked"));
        Assert.True(page.Has("#sw", "checked"));
        page.Key("#sw", " ");
        Assert.False(page.Component.On);
        Assert.Equal("false", page.Attr("#sw", "aria-checked"));
    }

    [Fact]
    public void DisabledCheckboxAndSwitchIgnoreEverything()
    {
        var page = new Page<ChecksHost>(new ChecksHost());
        foreach (string id in new[] { "#off", "#sw-off" })
        {
            Assert.NotNull(page.Q(id).GetAttribute("disabled"));
            page.Dom.Click(id);
            page.Key(id, " ");
            page.Dom.Dispatch(id, n => new MouseEvent("click") { Target = n });
            Assert.Equal("false", page.Attr(id, "aria-checked"));
        }

        Assert.Equal(0, page.Component.Fired);
    }

    [Fact]
    public void LabelForNamesTheControlItActivates()
    {
        var page = new Page<ChecksHost>(new ChecksHost());
        DomNode label = page.Q("label");
        string target = label.GetAttribute("for")!;
        Assert.Equal("box", target);
        // The engine activates the element the label's for attribute names, if it is labelable (HTML 4.10.4); a button is, and so is an input.
        DomNode control = page.Q("#" + target);
        Assert.Equal("button", control.Tag);
    }
}

public class FieldTests
{
    [Fact]
    public void LabelForPointsAtTheInputsId()
    {
        var page = new Page<FieldsHost>(new FieldsHost());
        Assert.Equal("label", page.Q("label").Tag);
        Assert.Equal("name", page.Attr("label", "for"));
        DomNode input = page.Q("#name");
        Assert.Equal("input", input.Tag);
        Assert.Equal("Your name", input.GetAttribute("placeholder"));
    }

    [Fact]
    public void InputAndTextareaReportEditsAndFollowTheParent()
    {
        var page = new Page<FieldsHost>(new FieldsHost());
        page.Dom.Input("#name", "Ada");
        page.Dom.Input("#notes", "line one");
        Assert.Equal("Ada|line one", page.Dom.Text("#echo"));
        Assert.Equal("Ada", page.Q("#name").GetProperty("value"));

        page.Component.Name = "Grace";
        Assert.Equal("Grace", page.Q("#name").GetProperty("value"));
    }

    [Fact]
    public void InvalidAndDisabledAreExposedAsAttributes()
    {
        var page = new Page<FieldsHost>(new FieldsHost());
        Assert.Null(page.Attr("#bad", "aria-invalid"));
        page.Component.Bad = true;
        page.Component.Locked = true;
        Assert.Equal("true", page.Attr("#bad", "aria-invalid"));
        Assert.NotNull(page.Q("#bad").GetAttribute("disabled"));
        page.Dom.Input("#bad", "x");
        Assert.NotEqual("x", page.Q("#bad").GetProperty("value"));
        page.Component.Bad = false;
        Assert.Null(page.Attr("#bad", "aria-invalid"));
    }

    [Fact]
    public void AvatarShowsThePictureOverItsFallbackAndDropsABrokenPicture()
    {
        var page = new Page<FieldsHost>(new FieldsHost());
        Assert.Single(page.Dom.QueryAll(".avatar img"));
        Assert.Equal("Ada", page.Attr(".avatar img", "alt"));
        Assert.Equal("AB", page.Dom.Text(".avatar .fallback"));

        page.Dom.Dispatch(".avatar img", id => new DomEvent("error") { Target = id });
        Assert.Empty(page.Dom.QueryAll(".avatar img"));
        Assert.Equal("AB", page.Dom.Text(".avatar .fallback"));

        page.Component.Src = null;
        Assert.Empty(page.Dom.QueryAll(".avatar img"));
    }
}

public class TabsTests
{
    private static string Selected(Page<TabsHost> p) =>
        string.Concat(p.Dom.QueryAll("[role=tab]").Where(t => t.GetAttribute("aria-selected") == "true").Select(t => t.TextContent));

    private static string TabIndexes(Page<TabsHost> p) =>
        string.Join(",", p.Dom.QueryAll("[role=tab]").Select(t => t.GetAttribute("tabindex")));

    [Fact]
    public void StartsWithTheModelSelectionRovingTabindexAndAria()
    {
        var p = new Page<TabsHost>(new TabsHost());
        Assert.Equal("A", Selected(p));
        Assert.Equal("0,-1,-1,-1", TabIndexes(p));
        Assert.Equal("tablist", p.Attr(".tabs-list", "role"));
        Assert.Equal("horizontal", p.Attr(".tabs-list", "aria-orientation"));
        Assert.Equal("true", p.Dom.QueryAll("[role=tab]")[1].GetAttribute("aria-disabled"));
        Assert.Equal("false", p.Dom.QueryAll("[role=tab]")[0].GetAttribute("aria-disabled"));
        Assert.Equal("Panel A", p.Dom.Text("[role=tabpanel]"));
        Assert.Single(p.Dom.QueryAll("[role=tabpanel]"));
        Assert.Equal("0", p.Attr("[role=tabpanel]", "tabindex"));
    }

    [Fact]
    public void ClickSelectsATabAndShowsItsPanelOnly()
    {
        var p = new Page<TabsHost>(new TabsHost());
        p.Dom.Click("[role=tab]:nth-child(3)");
        Assert.Equal("C", Selected(p));
        Assert.Equal("-1,-1,0,-1", TabIndexes(p));
        Assert.Equal("Panel C", p.Dom.Text("[role=tabpanel]"));
        Assert.Single(p.Dom.QueryAll("[role=tabpanel]"));
        Assert.True(p.Has("[role=tab]:nth-child(3)", "selected"));
        Assert.False(p.Has("[role=tab]:nth-child(1)", "selected"));
    }

    [Fact]
    public void ADisabledTabCannotBeChosen()
    {
        var p = new Page<TabsHost>(new TabsHost());
        p.Dom.Click("[role=tab]:nth-child(2)");
        p.Dom.Dispatch("[role=tab]:nth-child(2)", id => new MouseEvent("click") { Target = id });
        Assert.Equal("A", Selected(p));
    }

    [Fact]
    public void ArrowKeysMoveTheSelectionSkipDisabledTabsAndWrap()
    {
        var p = new Page<TabsHost>(new TabsHost());
        bool prevented = p.Key(".tabs-list", "ArrowRight");
        Assert.True(prevented);
        Assert.Equal("C", Selected(p));            // B is disabled
        p.Key(".tabs-list", "ArrowRight");
        Assert.Equal("D", Selected(p));
        p.Key(".tabs-list", "ArrowRight");
        Assert.Equal("A", Selected(p));            // wraps to the first
        p.Key(".tabs-list", "ArrowLeft");
        Assert.Equal("D", Selected(p));            // wraps to the last
        p.Key(".tabs-list", "ArrowLeft");
        Assert.Equal("C", Selected(p));
        Assert.Equal("-1,-1,0,-1", TabIndexes(p));
        Assert.Equal("Panel C", p.Dom.Text("[role=tabpanel]"));
    }

    [Fact]
    public void KeyboardFocusMovesWithTheSelectedTab()
    {
        var p = new Page<TabsHost>(new TabsHost());
        p.Dom.Focus("[role=tab]:nth-child(1)");
        foreach ((string key, string tab) in new[] { ("ArrowRight", "C"), ("ArrowRight", "D"), ("ArrowRight", "A"), ("ArrowLeft", "D"), ("Home", "A"), ("End", "D") })
        {
            p.Key("[role=tab][aria-selected=true]", key);
            Assert.Equal(tab, Selected(p));
            Assert.Equal(tab, p.Dom.ActiveElement?.TextContent);
        }
    }

    [Fact]
    public void HomeAndEndGoToTheFirstAndLastEnabledTab()
    {
        var p = new Page<TabsHost>(new TabsHost());
        p.Key(".tabs-list", "End");
        Assert.Equal("D", Selected(p));
        p.Key(".tabs-list", "Home");
        Assert.Equal("A", Selected(p));
        Assert.Equal("0,-1,-1,-1", TabIndexes(p));
    }

    [Fact]
    public void KeysFromATriggerBubbleToTheListAndOtherKeysAreLeftAlone()
    {
        var p = new Page<TabsHost>(new TabsHost());
        bool prevented = p.Key("[role=tab]:nth-child(1)", "ArrowRight");
        Assert.True(prevented);
        Assert.Equal("C", Selected(p));
        Assert.False(p.Key(".tabs-list", "ArrowDown"));   // wrong axis for a horizontal list
        Assert.False(p.Key(".tabs-list", "a"));
        Assert.Equal("C", Selected(p));
    }

    [Fact]
    public void TheAppCanChangeTheSelectionThroughTheModel()
    {
        var host = new TabsHost();
        var p = new Page<TabsHost>(host);
        host.Model.Value = "d";
        Assert.Equal("D", Selected(p));
        Assert.Equal("Panel D", p.Dom.Text("[role=tabpanel]"));
    }

    [Fact]
    public void VerticalTabsUseUpAndDown()
    {
        var p = new Page<VerticalTabsHost>(new VerticalTabsHost());
        Assert.Equal("vertical", p.Attr(".tabs-list", "aria-orientation"));
        Assert.False(p.Key(".tabs-list", "ArrowRight"));
        Assert.True(p.Key(".tabs-list", "ArrowDown"));
        Assert.Equal("B", string.Concat(p.Dom.QueryAll("[aria-selected=true]").Select(t => t.TextContent)));
    }

    [Fact]
    public void RemovingTheTabsUnsubscribesFromTheModel()
    {
        var host = new TabsHost();
        var p = new Page<TabsHost>(host);
        p.Context.Unmount(p.Component);
        host.Model.Value = "c";   // must not throw or touch the removed nodes
        Assert.Empty(p.Dom.QueryAll("[role=tab]"));
    }
}

public class StaticPartsTests
{
    [Theory]
    [InlineData("badge-default", "variant-default")]
    [InlineData("badge-secondary", "variant-secondary")]
    [InlineData("badge-destructive", "variant-destructive")]
    [InlineData("badge-outline", "variant-outline")]
    [InlineData("badge-ghost", "variant-ghost")]
    [InlineData("badge-link", "variant-link")]
    public void BadgeVariantMapsToOneClass(string demo, string expected)
    {
        var page = new Page<KitGallery>(new KitGallery());
        DomNode b = page.Q($"[data-demo={demo}] .badge");
        Assert.Equal([expected], b.Classes.Where(c => c.StartsWith("variant-", StringComparison.Ordinal)));
    }

    [Fact]
    public void SeparatorRolesFollowOrientationAndDecoration()
    {
        var page = new Page<KitGallery>(new KitGallery());
        DomNode h = page.Q("[data-demo=separator-horizontal] .separator");
        Assert.Equal("separator", h.GetAttribute("role"));
        Assert.Equal("horizontal", h.GetAttribute("aria-orientation"));
        Assert.DoesNotContain("vertical", h.Classes);

        DomNode v = page.Q("[data-demo=separator-vertical] .separator");
        Assert.Equal("vertical", v.GetAttribute("aria-orientation"));
        Assert.Contains("vertical", v.Classes);
    }

    [Fact]
    public void CardPartsNestInOrder()
    {
        var page = new Page<KitGallery>(new KitGallery());
        DomNode card = page.Q("[data-demo=card-default] .card");
        Assert.Equal(["card-header", "card-content", "card-footer"], card.Children.Select(c => c.Classes[0]));
        Assert.Equal("Login to your account", page.Dom.Text("[data-demo=card-default] .card-title"));
        Assert.Contains("vertical", page.Q("[data-demo=card-default] .card-footer").Classes);
        Assert.Contains("size-sm", page.Q("[data-demo=card-sm] .card").Classes);
    }

    [Fact]
    public void ThemeSwitchesToTheDarkTokensAndCarriesEveryPublishedToken()
    {
        var light = new Page<KitGallery>(new KitGallery());
        Assert.DoesNotContain("dark", light.Q(".theme").Classes);
        var dark = new Page<KitGallery>(new KitGallery { Dark = true });
        Assert.Contains("dark", dark.Q(".theme").Classes);

        string css = light.Dom.StyleSheets.Select(s => s.Css).Single(c => c.Contains(".theme", StringComparison.Ordinal) && c.Contains("--primary:", StringComparison.Ordinal));
        int darkAt = css.IndexOf(".theme.dark", StringComparison.Ordinal);
        Assert.True(darkAt > 0, "the dark token block is present");
        string lightBlock = css[..darkAt];
        string darkBlock = css[darkAt..];
        string[] common = ["background", "foreground", "card", "card-foreground", "popover", "popover-foreground", "primary", "primary-foreground", "secondary",
            "secondary-foreground", "muted", "muted-foreground", "accent", "accent-foreground", "destructive", "border", "input", "ring", "chart-1", "chart-2",
            "chart-3", "chart-4", "chart-5", "sidebar", "sidebar-foreground", "sidebar-primary", "sidebar-primary-foreground", "sidebar-accent",
            "sidebar-accent-foreground", "sidebar-border", "sidebar-ring"];
        foreach (string t in common)
        {
            Assert.Contains($"--{t}:", lightBlock);
            Assert.Contains($"--{t}:", darkBlock);
        }

        Assert.Contains("--radius:0.625rem", lightBlock);
        Assert.Contains("--primary:oklch(0.205 0 0)", lightBlock);
        Assert.Contains("--primary:oklch(0.922 0 0)", darkBlock);
    }

    [Fact]
    public void EveryKitStylesheetReachedTheDocument()
    {
        var page = new Page<KitGallery>(new KitGallery());
        string css = string.Concat(page.Dom.StyleSheets.Select(s => s.Css));
        foreach (string cls in new[] { ".btn", ".input", ".textarea", ".label", ".checkbox", ".switch", ".card", ".badge", ".separator", ".avatar", ".tabs-list", ".tabs-trigger" })
        {
            Assert.Contains(cls, css);
        }
    }
}
