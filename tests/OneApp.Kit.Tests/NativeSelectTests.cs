using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

/// <summary>NativeSelect is the system's own select in the kit's look: a caller's value, attributes and class reach the select element.</summary>
public class NativeSelectTests
{
    [Fact]
    public void TheSelectCarriesTheCallersAttributesAndClass()
    {
        var page = new Page<NativeSelectHost>(new NativeSelectHost());
        DomNode s = page.Q("#plan");
        Assert.Equal("select", s.Tag);
        Assert.Contains("select", s.Classes);
        Assert.Contains("wide", s.Classes);
        Assert.Equal("n", s.GetAttribute("data-test"));
        Assert.Equal("Plan", s.GetAttribute("aria-label"));
        Assert.Equal("native-select", s.GetAttribute("data-slot"));
    }

    [Fact]
    public void ChoosingAnOptionReportsTheValueAndAParentCanSetIt()
    {
        var page = new Page<NativeSelectHost>(new NativeSelectHost());
        page.Dom.Input("#plan", "pro");
        Assert.Equal("pro", page.Component.Plan);
        Assert.Equal("pro", page.Dom.Text("#state"));
        page.Component.Plan = "free";
        Assert.Equal("free", page.Q("#plan").GetProperty("value"));
    }

    [Fact]
    public void ADisabledInvalidListSaysSo()
    {
        var page = new Page<NativeSelectHost>(new NativeSelectHost());
        DomNode s = page.Q("#off");
        Assert.NotNull(s.GetAttribute("disabled"));
        Assert.Equal("true", s.GetAttribute("aria-invalid"));
    }
}
