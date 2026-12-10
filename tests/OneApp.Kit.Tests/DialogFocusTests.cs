using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

/// <summary>A dialog whose open state belongs to the page gives focus back to where it came from (WAI-ARIA dialog pattern).</summary>
public class DialogFocusTests
{
    private static Page<StateDialogHost> Make()
    {
        var page = new Page<StateDialogHost>(new StateDialogHost());
        page.Dom.Viewport = new DomSize(800, 600);
        return page;
    }

    [Theory]
    [InlineData("Escape")]
    [InlineData("backdrop")]
    public void ClosingAPageOpenedDialogFocusesTheElementThatHadFocus(string how)
    {
        var p = Make();
        p.Dom.Click("#plain");
        Assert.True(p.Dom.IsFocused("#sd-input"));
        if (how == "Escape")
        {
            p.Dom.Press("Escape");
        }
        else
        {
            p.Dom.Click("[data-slot=dialog-overlay]");
        }

        Assert.Null(p.Dom.Query("[data-slot=dialog-content]"));
        Assert.True(p.Dom.IsFocused("#plain"));
    }

    [Fact]
    public void ReopeningStillReturnsFocusToThePageButton()
    {
        var p = Make();
        p.Dom.Click("#plain");
        p.Dom.Press("Escape");
        p.Dom.Click("#plain");
        p.Dom.Press("Escape");
        Assert.True(p.Dom.IsFocused("#plain"));
    }
}
