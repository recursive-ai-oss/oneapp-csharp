using OneApp.Accessibility;
using OnePlatform;
using OnePlatform.Accessibility;

namespace OneApp.Tests;

// What an assistive technology is told follows the layout the window shows: a media query that swaps a sidebar for a tab bar on a narrow window
// must swap them in the accessibility tree too.
public sealed class ResponsiveAccessibilityTests
{
    private const string Page = """
        <html><head><title>Responsive</title><style>
        body { margin: 0; font-size: 14px }
        .sidebar { display: block }
        .tabs { display: none }
        @media (max-width: 600px) { .sidebar { display: none } .tabs { display: block } }
        </style></head><body>
        <nav class="sidebar"><button id="side" style="width:100px;height:30px">Sidebar item</button></nav>
        <nav class="tabs"><button id="tab" style="width:100px;height:30px">Tab item</button></nav>
        </body></html>
        """;

    private static bool Shows(int width, string name)
    {
        using var host = AppHost.Create(new AppOptions(Page)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = width,
            Height = 300,
            Title = "Responsive",
            AppId = "org.example.Responsive",
            Accessibility = AccessibilityMode.Off,
        });
        host.Step(0);
        using var hub = new PlatformAccessibility(host, AccessibilityMode.On, "Responsive", requireSupport: false);
        hub.Attach(host.MainWindow);
        return hub.Snapshot.ById.Values.Any(n => n.Name == name);
    }

    [Fact]
    public void ANarrowWindowOffersTheTabsAndNotTheSidebar()
    {
        Assert.True(Shows(400, "Tab item"));
        Assert.False(Shows(400, "Sidebar item"));
    }

    [Fact]
    public void AWideWindowOffersTheSidebarAndNotTheTabs()
    {
        Assert.True(Shows(900, "Sidebar item"));
        Assert.False(Shows(900, "Tab item"));
    }
}
