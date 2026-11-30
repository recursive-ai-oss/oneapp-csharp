using OneApp.Kit.Gallery;
using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

public class TableTests
{
    private static Page<DataGallery> Mount(string demo) => new(new DataGallery { Show = demo });

    [Fact]
    public void TableUsesTheHtmlTableElementsInOrder()
    {
        var page = Mount("table");
        DomNode container = page.Q("[data-demo=table] .table-container");
        Assert.Equal("div", container.Tag);
        DomNode table = Assert.Single(container.Children);
        Assert.Equal("table", table.Tag);
        Assert.Equal(["caption", "thead", "tbody", "tfoot"], table.Children.Select(c => c.Tag));
        Assert.Equal(["table-caption", "table-header", "table-body", "table-footer"], table.Children.Select(c => c.GetAttribute("data-slot")));

        Assert.Equal(4, page.Dom.QueryAll("thead th").Count);
        Assert.Equal(7, page.Dom.QueryAll("tbody tr").Count);
        Assert.Equal(28, page.Dom.QueryAll("tbody td").Count);
        Assert.Equal("A list of your recent invoices.", page.Dom.Text("caption"));
    }

    [Fact]
    public void HeadingsLabelTheirColumnAndTakeWidthAndAlignment()
    {
        var page = Mount("table");
        var heads = page.Dom.QueryAll("thead th");
        Assert.All(heads, h => Assert.Equal("col", h.GetAttribute("scope")));
        Assert.Equal("100px", heads[0].Style["width"]);
        Assert.False(heads[1].Style.ContainsKey("width"));
        Assert.Contains("align-end", heads[3].Classes);
        Assert.DoesNotContain("align-end", heads[0].Classes);
    }

    [Fact]
    public void CellsCarryAlignmentWeightAndSpan()
    {
        var page = Mount("table");
        var first = page.Dom.QueryAll("tbody tr:nth-child(1) td");
        Assert.Contains("medium", first[0].Classes);
        Assert.DoesNotContain("medium", first[1].Classes);
        Assert.Contains("align-end", first[3].Classes);
        Assert.All(first, c => Assert.Null(c.GetAttribute("colspan")));

        var total = page.Dom.QueryAll("tfoot td");
        Assert.Equal("3", total[0].GetAttribute("colspan"));
        Assert.Equal("Total", page.Dom.Text("tfoot td"));
    }

    [Fact]
    public void RowsAreNotSelectedUnlessTheAppSaysSo()
    {
        var page = Mount("table-selected");
        var rows = page.Dom.QueryAll("tbody tr");
        Assert.Equal(3, rows.Count);
        Assert.Equal("Invoices", page.Q("table").GetAttribute("aria-label"));
        Assert.Equal([false, true, false], rows.Select(r => r.Classes.Contains("selected")));
        Assert.Equal([null, "selected", null], rows.Select(r => r.GetAttribute("data-state")));
        Assert.Equal([null, "true", null], rows.Select(r => r.GetAttribute("aria-selected")));
    }

    [Fact]
    public void SelectingARowFromCodeUpdatesItsStateAndClearsIt()
    {
        var page = new Page<DataHost>(new DataHost());
        DomNode row = page.Q("tbody tr:nth-child(1)");
        Assert.Null(row.GetAttribute("aria-selected"));

        page.Component.Picked = true;
        Assert.Equal("true", row.GetAttribute("aria-selected"));
        Assert.Equal("selected", row.GetAttribute("data-state"));
        Assert.Contains("selected", row.Classes);
        Assert.Null(page.Q("tbody tr:nth-child(2)").GetAttribute("aria-selected"));

        page.Component.Picked = false;
        Assert.Null(row.GetAttribute("aria-selected"));
        Assert.Null(row.GetAttribute("data-state"));
        Assert.DoesNotContain("selected", row.Classes);
    }

    [Fact]
    public void GalleryDemosAreBuiltOnlyWhenAsked()
    {
        var only = Mount("table-actions");
        Assert.Single(only.Dom.QueryAll("table"));
        Assert.Equal(3, only.Dom.QueryAll("tbody tr").Count);
        Assert.Equal(3, only.Dom.QueryAll("tbody button[aria-label='Open menu']").Count);
        Assert.Equal(7, new Page<DataGallery>(new DataGallery()).Dom.QueryAll("[data-demo]").Count);
    }
}

public class ScrollAreaTests
{
    [Fact]
    public void ViewportIsAFocusableScrollerInsideTheArea()
    {
        var page = new Page<DataGallery>(new DataGallery { Show = "scroll-area" });
        DomNode area = page.Q("[data-demo=scroll-area] .scroll-area");
        Assert.Equal("12rem", area.Style["width"]);
        Assert.Equal("18rem", area.Style["height"]);
        Assert.Contains("bordered", area.Classes);

        DomNode viewport = Assert.Single(area.Children);
        Assert.Equal("scroll-area-viewport", viewport.GetAttribute("data-slot"));
        Assert.Equal("0", viewport.GetAttribute("tabindex"));
        Assert.Null(viewport.GetAttribute("role"));
        Assert.Contains("vertical", viewport.Classes);
        Assert.Equal("vertical", viewport.GetAttribute("data-orientation"));
        Assert.Equal("Tags", page.Dom.Text("[data-demo=scroll-area] h4"));
        Assert.Equal(50, page.Dom.QueryAll("[data-demo=scroll-area] .tag").Count);
    }

    [Fact]
    public void LabelledAreaIsARegionAndDirectionTracksTheParameter()
    {
        var page = new Page<DataHost>(new DataHost());
        DomNode viewport = page.Q(".scroll-area .viewport");
        Assert.Null(viewport.GetAttribute("role"));
        Assert.Contains("vertical", viewport.Classes);

        page.Component.Label = "Notes";
        Assert.Equal("region", viewport.GetAttribute("role"));
        Assert.Equal("Notes", viewport.GetAttribute("aria-label"));

        page.Component.Direction = ScrollDirection.Horizontal;
        Assert.Contains("horizontal", viewport.Classes);
        Assert.DoesNotContain("vertical", viewport.Classes);
        Assert.Equal("horizontal", viewport.GetAttribute("data-orientation"));

        page.Component.Direction = ScrollDirection.Both;
        Assert.DoesNotContain("horizontal", viewport.Classes);
        Assert.DoesNotContain("vertical", viewport.Classes);
        Assert.Equal("both", viewport.GetAttribute("data-orientation"));
    }

    [Fact]
    public void KeyboardUserTabsOntoTheViewport()
    {
        var page = new Page<DataGallery>(new DataGallery { Show = "scroll-area-both" });
        DomNode viewport = page.Q("[data-demo=scroll-area-both] .viewport");
        Assert.Equal("region", viewport.GetAttribute("role"));
        Assert.Equal("Long rows", viewport.GetAttribute("aria-label"));
        Assert.True(ReferenceDocument.IsFocusable(viewport));
        page.Dom.Press("Tab");
        Assert.True(page.Dom.IsFocused("[data-demo=scroll-area-both] .viewport"));
    }
}
