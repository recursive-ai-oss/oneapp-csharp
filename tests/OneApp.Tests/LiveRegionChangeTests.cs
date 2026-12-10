using OneApp.Accessibility;
using OnePlatform;
using OnePlatform.Accessibility;

namespace OneApp.Tests;

// What the platform accessibility path says when live regions change: a notification with the text and its urgency, for UI Automation and
// NSAccessibility, from the same decision the AT-SPI announcement uses.
public sealed class LiveRegionChangeTests : IDisposable
{
    private const string Page = """
        <html><head><title>Live</title></head><body style="margin:0;font-size:14px">
        <div id="polite" aria-live="polite">ready</div>
        <div id="alert" role="alert"></div>
        <div id="plain">still</div>
        </body></html>
        """;

    private readonly AppHost _host;
    private readonly PlatformAccessibility _hub;

    public LiveRegionChangeTests()
    {
        _host = AppHost.Create(new AppOptions(Page)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 400,
            Height = 300,
            Title = "Live",
            AppId = "org.example.Live",
            Accessibility = AccessibilityMode.Off,
        });
        _host.Step(0);
        _hub = new PlatformAccessibility(_host, AccessibilityMode.On, "Live", requireSupport: false);
        _hub.Attach(_host.MainWindow);
    }

    public void Dispose()
    {
        _hub.Dispose();
        _host.Dispose();
    }

    private List<AccessibilityChange> Change(params (string Id, string Text)[] edits)
    {
        var prev = _hub.Snapshot;
        var page = _host.MainWindow.Page!;
        foreach (var (id, text) in edits)
        {
            page.SetTextContent(page.FindElement(id), text, TestContext.Current.CancellationToken);
        }

        _host.MainWindow.Invalidate();
        _hub.MarkDirty();
        _host.Step(0);
        return AccessibilityDiff.Compare(prev, _hub.Snapshot);
    }

    [Fact]
    public void ALiveRegionsNewTextIsAnAnnouncementWithItsUrgency()
    {
        var said = Change(("polite", "ready, saved"), ("alert", "Disk full"), ("plain", "changed")).Where(c => c.Kind == AccessibilityNotificationKind.Announcement).ToList();
        Assert.Contains(said, c => c.Text == ", saved" && !c.Assertive);
        Assert.Contains(said, c => c.Text == "Disk full" && c.Assertive);
        Assert.DoesNotContain(said, c => c.Text!.Contains("changed", StringComparison.Ordinal));
    }

    [Fact]
    public void NothingIsSaidWhenNoLiveRegionChanged()
    {
        Assert.DoesNotContain(Change(("plain", "other")), c => c.Kind == AccessibilityNotificationKind.Announcement);
    }
}
