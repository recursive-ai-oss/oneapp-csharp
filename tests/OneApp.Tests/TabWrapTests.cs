using OnePlatform;

namespace OneApp.Tests;

/// <summary>Tab and Shift+Tab at the ends of a window, with <c>WrapTabNavigation</c> on and off, in a markup page, an HTML page and a second window.</summary>
public sealed class TabWrapTests
{
    private const string Html = "<input id=a><input id=b><button id=c>Go</button>";

    private static AppHost Open(bool markup, bool wrap) =>
        AppHost.Create(markup
            ? new AppOptions(new TabStops()) { Backend = PlatformBackendKind.Headless, UseGpu = false, WrapTabNavigation = wrap }
            : new AppOptions(Html) { Backend = PlatformBackendKind.Headless, UseGpu = false, WrapTabNavigation = wrap });

    private static string? Press(AppHost host, AppWindow window, bool shift)
    {
        var inj = host.Platform.Injector;
        var id = window.Window.Id;
        if (shift)
        {
            inj.Key(id, Key.LeftShift, true);
        }

        inj.KeyPress(id, Key.Tab);
        if (shift)
        {
            inj.Key(id, Key.LeftShift, false);
        }

        host.Step(0);
        var focused = window.Page!.FocusedElement;
        return focused.IsNull ? null : focused.Id;
    }

    private static void Cases(AppHost host, AppWindow window, bool wrap)
    {
        // Tab with nothing focused starts at the first stop and walks to the last.
        Assert.Equal("a", Press(host, window, false));
        Assert.Equal("b", Press(host, window, false));
        Assert.Equal("c", Press(host, window, false));
        if (wrap)
        {
            // Past the last: the first. Before the first: the last.
            Assert.Equal("a", Press(host, window, false));
            Assert.Equal("c", Press(host, window, true));
            Assert.Equal("b", Press(host, window, true));
            return;
        }

        // Past the last: focus is cleared; the next Tab enters at the first.
        Assert.Null(Press(host, window, false));
        Assert.Equal("a", Press(host, window, false));

        // Before the first: focus is cleared too, and Shift+Tab from nothing enters at the last.
        Assert.Null(Press(host, window, true));
        Assert.Equal("c", Press(host, window, true));
        Assert.Equal("b", Press(host, window, true));
        Assert.Equal("a", Press(host, window, true));
        Assert.Null(Press(host, window, true));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void MainWindowAtTheEnds(bool markup, bool wrap)
    {
        using var host = Open(markup, wrap);
        host.Step(0);
        Cases(host, host.MainWindow, wrap);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SecondWindowHonoursItsOwnSetting(bool wrap)
    {
        using var host = Open(markup: false, wrap: !wrap);
        var second = host.OpenWindow(new AppWindowOptions(Html) { WrapTabNavigation = wrap });
        host.Step(0);
        Cases(host, second, wrap);
    }

    [Fact]
    public void ASecondMarkupWindowHonoursItsOwnSetting()
    {
        using var host = Open(markup: false, wrap: true);
        var second = host.OpenWindow(new AppWindowOptions(new TabStops()) { WrapTabNavigation = false });
        host.Step(0);
        Cases(host, second, wrap: false);
    }
}
