using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// CSS Overflow 5 scroll controls in a window: <c>::scroll-button()</c> scrolls its container when clicked or activated from the keyboard,
/// and <c>::scroll-marker</c> boxes in a <c>::scroll-marker-group</c> jump to their element and mark the one in view with <c>:target-current</c>.
/// </summary>
public sealed class ScrollControlsTests
{
    private const string Page = """
        <body style="margin:0;font:14px sans-serif;background:#fff">
        <div id="wrap" style="display:flex;flex-direction:column;width:300px;padding:10px">
        <div id="c" class="c">
          <div id="a" class="slide" style="background:#fbb">A</div>
          <div id="b" class="slide" style="background:#bfb">B</div>
          <div id="d" class="slide" style="background:#bbf">C</div>
        </div>
        </div>
        <style>
        .c { display:flex; width:300px; height:80px; overflow-x:auto; scroll-snap-type:x mandatory; scroll-marker-group:after; scrollbar-width:none; }
        .slide { flex:0 0 300px; height:80px; scroll-snap-align:start; }
        .c::scroll-button(right) { content:"→"; width:30px; height:30px; }
        .c::scroll-button(left) { content:"←"; width:30px; height:30px; }
        .c::scroll-marker-group { display:flex; gap:6px; padding:6px; }
        .slide::scroll-marker { content:""; width:14px; height:14px; border-radius:7px; background:#999; }
        .slide::scroll-marker:target-current { background:#000; }
        </style>
        </body>
        """;

    private static string Captures(string name)
    {
        var dir = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "scroll-controls");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    private static AppHost Open()
    {
        var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 340, Height = 220 });
        host.Step(0);
        return host;
    }

    private static void Click(AppHost host, float x, float y)
    {
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, x, y);
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
        host.Step(0);
    }

    private static void Press(AppHost host, Key key)
    {
        var inj = host.Platform.Injector;
        inj.Key(host.Window.Id, key, true);
        inj.Key(host.Window.Id, key, false);
        host.Step(0);
        host.Step(0);
    }

    private static double Left(AppHost host) => host.Page!.Layout.ScrollLeft(host.Page.FindElement("c"));

    // The first picture (A) is shown with the left button, the right button and three dots stacked under it, laid out in the page's column.
    private const float RightButtonX = 25, RightButtonY = 135, LeftButtonY = 105, DotsY = 163;

    private static float DotX(int i) => 23 + (20 * i);

    [Fact]
    public void ClickingAScrollButtonScrollsItsContainerAndAMarkerJumpsToItsPicture()
    {
        using var host = Open();
        Assert.Equal(0, Left(host));
        host.CaptureRasterized().SavePng(Captures("1-start.png"));

        Click(host, RightButtonX, RightButtonY);
        Assert.Equal(300, Left(host), 1);
        host.CaptureRasterized().SavePng(Captures("2-after-right-button.png"));

        Click(host, DotX(2), DotsY);
        Assert.Equal(600, Left(host), 1);
        host.CaptureRasterized().SavePng(Captures("3-after-third-marker.png"));

        Click(host, RightButtonX, LeftButtonY);
        Assert.Equal(300, Left(host), 1);

        Click(host, DotX(0), DotsY);
        Assert.Equal(0, Left(host), 1);
    }

    [Fact]
    public void TheKeyboardReachesTheScrollControlsAndEnterActivatesThem()
    {
        using var host = Open();
        var reached = false;
        for (var i = 0; i < 8 && !reached; i++)
        {
            Press(host, Key.Tab);
            Press(host, Key.Enter);
            reached = Left(host) > 0;
        }

        Assert.True(reached, "a control that Tab reaches scrolled the container when Enter was pressed");
        Assert.Equal(300, Left(host), 1);
        host.CaptureRasterized().SavePng(Captures("4-after-keyboard.png"));
        host.Platform.Injector.PointerMove(host.Window.Id, 200, 200);
        host.Step(0);
        host.CaptureRasterized().SavePng(Captures("4b-after-keyboard-next-frame.png"));
    }
}
