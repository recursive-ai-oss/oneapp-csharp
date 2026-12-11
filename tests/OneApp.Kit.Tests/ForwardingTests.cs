using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

/// <summary>Kit components hand a caller's class, style, data-*, native attributes and events to the element a shadcn/ui user expects.</summary>
public class ForwardingTests
{
    private static Page<ForwardHost> Mount() => new(new ForwardHost());

    [Theory]
    [InlineData("#b", "btn", "wide mt")]
    [InlineData("#in", "input", "grow")]
    [InlineData("#cb", "checkbox", "big")]
    [InlineData("#sw", "switch", "big")]
    [InlineData("#card", "card", "tall")]
    [InlineData("#bd", "badge", "b2")]
    [InlineData("#sp", "separator", "s2")]
    [InlineData("#lb", "label", "l2")]
    [InlineData("#tabs", "tabs", "t2")]
    [InlineData("#tl", "tabs-list", "tl2")]
    [InlineData("#tt", "tabs-trigger", "tt2")]
    [InlineData("#tc", "tabs-content", "tc2")]
    [InlineData("#sa", "scroll-area", "sa2")]
    [InlineData("#av", "avatar", "av2")]
    [InlineData("#tbl", "table", "tb2")]
    [InlineData("#tr", "table-row", "tr2")]
    [InlineData("#td", "table-cell", "td2")]
    [InlineData("#dlg", "dialog-content", "dlg2")]
    public void ClassIsMergedWithTheComponentsOwn(string selector, string own, string added)
    {
        var page = Mount();
        DomNode n = page.Q(selector);
        Assert.Contains(own, n.Classes);
        foreach (string c in added.Split(' '))
        {
            Assert.Contains(c, n.Classes);
        }
    }

    [Theory]
    [InlineData("#b", "btn")]
    [InlineData("#in", "inp")]
    [InlineData("#cb", "chk")]
    [InlineData("#sw", "sw")]
    [InlineData("#card", "card")]
    [InlineData("#bd", "badge")]
    [InlineData("#sp", "sep")]
    [InlineData("#lb", "lab")]
    [InlineData("#tabs", "tabs")]
    [InlineData("#tl", "tlist")]
    [InlineData("#tt", "ttrig")]
    [InlineData("#tc", "tcont")]
    [InlineData("#sa", "sa")]
    [InlineData("#av", "avatar")]
    [InlineData("#tbl", "table")]
    [InlineData("#tr", "trow")]
    [InlineData("#td", "tcell")]
    [InlineData("#dlg", "dlg")]
    public void DataAttributesReachTheElement(string selector, string value)
    {
        var page = Mount();
        Assert.Equal(value, page.Attr(selector, "data-k"));
    }

    [Fact]
    public void StyleReachesTheElementAndKeepsTheComponentsOwn()
    {
        var page = Mount();
        Assert.Equal("200px", page.Q("#b").Style["width"]);
        Assert.Equal("90px", page.Q("#card").Style["height"]);
    }

    [Fact]
    public void ThemeAndPopoverTakeClassAndData()
    {
        var page = Mount();
        DomNode theme = page.Q("[data-k=theme]");
        Assert.Contains("theme", theme.Classes);
        Assert.Contains("th2", theme.Classes);
        Assert.Contains("dark", theme.Classes);
        DomNode pop = page.Q("[data-k=pop]");
        Assert.Contains("pop2", pop.Classes);
        Assert.Contains("panel", pop.Classes);
        DomNode title = page.Q("[data-k=dtitle]");
        Assert.Contains("dt2", title.Classes);
        Assert.Contains("pad", page.Q("[data-k=cc]").Classes);
    }

    [Fact]
    public void FormAttributesReachTheNativeControl()
    {
        var page = Mount();
        DomNode input = page.Q("#in");
        Assert.Equal("5", input.GetAttribute("maxlength"));
        Assert.Equal("1", input.GetAttribute("min"));
        Assert.Equal("9", input.GetAttribute("max"));
        Assert.Equal("2", input.GetAttribute("step"));
        Assert.Equal("email", input.GetAttribute("autocomplete"));
        Assert.Equal("[a-z]+", input.GetAttribute("pattern"));
        Assert.NotNull(input.GetAttribute("autofocus"));
        DomNode area = page.Q("#ta");
        Assert.Equal("6", area.GetAttribute("rows"));
        Assert.Equal("40", area.GetAttribute("maxlength"));
        Assert.Equal("false", area.GetAttribute("spellcheck"));
        Assert.Equal("hint", page.Attr("#cb", "aria-describedby"));
    }

    [Fact]
    public void EventsReachTheElementBesideTheComponentsOwnHandlers()
    {
        var page = Mount();
        page.Dom.Dispatch("#b", id => new KeyboardEvent("keydown") { Target = id, Key = "Enter", Code = "Enter" });
        page.Dom.Dispatch("#in", id => new KeyboardEvent("keydown") { Target = id, Key = "Enter", Code = "Enter" });
        page.Dom.Dispatch("#cb", id => new KeyboardEvent("keydown") { Target = id, Key = "a", Code = "KeyA" });
        Assert.Equal(3, page.Component.Keys);
        page.Dom.Click("#b");
        Assert.Equal(1, page.Component.Clicks);
    }

    [Fact]
    public void BindValueStillFlowsThroughTheForwardingInput()
    {
        var page = Mount();
        page.Dom.Input("#in", "abc");
        Assert.Equal("abc", page.Component.Text);
    }
}
