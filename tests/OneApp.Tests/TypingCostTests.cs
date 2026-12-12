using OneApp;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// What typing in a field costs must not grow with what else the page holds. The wall-clock numbers live in the BigPage sample; these tests count
/// the document-wide searches a keystroke may trigger, which is what made typing slow on a page of tens of thousands of elements.
/// </summary>
public sealed class TypingCostTests
{
    private static string Page(int rows)
    {
        var sb = new System.Text.StringBuilder("<!DOCTYPE html><body style=\"margin:0;font:14px/20px sans-serif\"><label for=\"f\">Name</label><input id=\"f\" style=\"width:200px;height:24px\"><div>");
        for (var i = 0; i < rows; i++)
        {
            sb.Append("<p style=\"margin:0\">row ").Append(i).Append("</p>");
        }

        return sb.Append("</div></body>").ToString();
    }

    private static AppHost Open(int rows)
    {
        var host = AppHost.Create(new AppOptions(Page(rows)) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 600, Height = 400 });
        host.Step(0);
        var b = host.BoundsOf("f")!.Value;
        var inj = host.Platform.Injector;
        var w = host.MainWindow.Window.Id;
        inj.PointerMove(w, b.X + 5, b.Y + 5);
        inj.PointerButton(w, MouseButton.Left, true);
        inj.PointerButton(w, MouseButton.Left, false);
        host.Step(0);
        return host;
    }

    [Theory]
    [InlineData(100)]
    [InlineData(5000)]
    public void TypingDescribesTheFormWithoutSearchingTheDocumentAgain(int rows)
    {
        using var host = Open(rows);
        var window = host.MainWindow;
        var runs = window.AutofillRuns;
        var searches = window.AutofillSearches;
        var viewportScans = window.ViewportFitScans;
        var inj = host.Platform.Injector;
        for (var i = 0; i < 20; i++)
        {
            inj.Text(window.Window.Id, "k");
            host.Step(0);
        }

        Assert.Equal("kkkkkkkkkkkkkkkkkkkk", host.TextOf("f"));
        // The system was told of each change, from the lists already found, and the document was not searched for them again.
        Assert.True(window.AutofillRuns > runs);
        Assert.Equal(searches, window.AutofillSearches);
        Assert.Equal(viewportScans, window.ViewportFitScans);
        Assert.Equal("Name", window.Window.AutofillFields.Single().Label);
    }

    [Fact]
    public void AnEditToTheDocumentIsSeenByTheNextDescription()
    {
        using var host = Open(50);
        var window = host.MainWindow;
        var page = window.Page!;
        var searches = window.AutofillSearches;
        page.SetTextContent(page.FindElement("f").Parent.FirstChild, "Full name", TestContext.Current.CancellationToken);
        host.Step(0);
        host.Platform.Injector.Text(window.Window.Id, "k");
        host.Step(0);
        Assert.True(window.AutofillSearches > searches);
        Assert.Equal("Full name", window.Window.AutofillFields.Single().Label);
    }
}
