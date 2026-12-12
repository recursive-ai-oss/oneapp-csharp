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
        <div id="quiet" role="status" aria-live="off">hush</div>
        <div id="feed" role="log">first</div>
        <div id="status" role="status">ok</div>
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
        _hub.TakeChanges();
        var page = _host.MainWindow.Page!;
        foreach (var (id, text) in edits)
        {
            page.SetTextContent(page.FindElement(id), text, TestContext.Current.CancellationToken);
        }

        _host.MainWindow.Invalidate();
        _hub.MarkDirty();
        _host.Step(0);
        var next = _hub.Snapshot;
        return AccessibilityDiff.Compare(_hub.TakeChanges(), next);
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
    public void AChangedLiveRegionRaisesItsOwnChangeEventBesideTheAnnouncement()
    {
        var changes = Change(("polite", "ready, saved"), ("alert", "Disk full"), ("plain", "changed"), ("quiet", "shh"));
        var regions = changes.Where(c => c.Kind == AccessibilityNotificationKind.LiveRegionChanged).Select(c => c.Id).ToHashSet();
        var snap = _hub.Snapshot;
        Assert.Equal(2, regions.Count);
        Assert.All(regions, id => Assert.True(snap.ById[id].Live > 0));
        Assert.Contains(regions, id => snap.ById[id].AriaRole == "alert");
        Assert.Equal(2, changes.Count(c => c.Kind == AccessibilityNotificationKind.Announcement));
    }

    [Fact]
    public void LiveSettingsReachThePlatformNodesFromAriaLiveAndRoles()
    {
        var snap = _hub.Snapshot;
        AccessibleLive Of(string text) => AccessibilityMap.ToNode(snap.ById.Values.First(n => n.Spoken == text && n.AriaRole is not ("StaticText" or "document"))).Live;
        Assert.Equal(AccessibleLive.Polite, Of("ready"));
        Assert.Equal(AccessibleRole.Group, AccessibilityMap.ToNode(snap.ById.Values.First(n => n.Spoken == "ready" && n.AriaRole is not ("StaticText" or "document"))).Role);
        Assert.Equal(AccessibleLive.Off, Of("hush"));
        Assert.Equal(AccessibleLive.Polite, Of("first"));
        Assert.Equal(AccessibleLive.Polite, Of("ok"));
        Assert.Equal(AccessibleLive.Default, Of("still"));
        Assert.Equal(AccessibleLive.Assertive, AccessibilityMap.ToNode(snap.ById.Values.First(n => n.AriaRole == "alert")).Live);
    }

    [Fact]
    public void NothingIsSaidWhenNoLiveRegionChanged()
    {
        Assert.DoesNotContain(Change(("plain", "other")), c => c.Kind == AccessibilityNotificationKind.Announcement);
    }
}
