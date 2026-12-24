using OnePlatform;
using Xunit;

namespace OneApp.Tests;

/// <summary>
/// A focused text field shows its caret, the caret blinks on the host clock, and a selection paints its highlight, in the pixels a window
/// presents. The page is hosted as an app window hosts it: its retained display list, updated after each input and clock step.
/// </summary>
public sealed class CaretTests
{
    // Browsers' highlight behind selected text in a focused text field, drawn when a page sets no ::selection colour.
    private const byte SelR = 51, SelG = 103, SelB = 209;

    private const string Page = "<body style='margin:0;background:#fff'><input id='f' style='position:absolute;left:20px;top:20px;width:200px;height:30px;box-sizing:border-box;"
        + "border:1px solid #888;padding:0 6px;font-size:16px;color:#000;background:#fff;outline:none'></body>";

    private static AppHost Open() =>
        AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 120 });

    private static void Focus(AppHost host)
    {
        var b = host.BoundsOf("f")!.Value;
        var injector = host.Platform.Injector;
        injector.PointerMove(host.Window.Id, b.X + 100, b.Y + 15);
        injector.PointerButton(host.Window.Id, MouseButton.Left, true);
        injector.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
    }

    /// <summary>Counts the pixels inside the field's content box (inside its border and padding) that satisfy the test.</summary>
    private static int Count(CapturedFrame f, Func<byte, byte, byte, bool> test)
    {
        var n = 0;
        for (var y = 23; y < 47; y++)
        {
            for (var x = 27; x < 213; x++)
            {
                var o = ((y * f.Width) + x) * 4;
                n += test(f.Rgba[o], f.Rgba[o + 1], f.Rgba[o + 2]) ? 1 : 0;
            }
        }

        return n;
    }

    private static bool Ink(byte r, byte g, byte b) => r < 200 || g < 200 || b < 200;

    private static bool SelectionBlue(byte r, byte g, byte b) => Math.Abs(r - SelR) <= 2 && Math.Abs(g - SelG) <= 2 && Math.Abs(b - SelB) <= 2;

    [Fact]
    public void AFocusedFieldShowsItsCaretAndItBlinksOnTheHostClock()
    {
        using var host = Open();
        host.Step(0);
        Focus(host);
        var screen = host.Windows[0].Screen;
        var t = screen.Now;

        Assert.True(Count(host.CaptureRasterized(), Ink) > 0, "no caret right after focusing");

        // The caret is solid after the last input, off in the next half period of 500 ms and on again in the one after.
        screen.Advance(t + 600);
        Assert.Equal(0, Count(host.CaptureRasterized(), Ink));
        Assert.True(screen.NextWake(t + 600) <= t + 1000, "the page asks for no wake-up at the next blink");

        screen.Advance(t + 1100);
        Assert.True(Count(host.CaptureRasterized(), Ink) > 0, "the caret did not come back");
    }

    [Fact]
    public void TypingKeepsTheCaretOnAndShowsItAfterTheText()
    {
        using var host = Open();
        host.Step(0);
        Focus(host);
        host.Platform.Injector.Text(host.Window.Id, "Ada");
        host.Step(0);
        var withCaret = host.CaptureRasterized();
        var screen = host.Windows[0].Screen;
        screen.Advance(screen.Now + 600);
        var withoutCaret = host.CaptureRasterized();
        Assert.True(Count(withCaret, Ink) > Count(withoutCaret, Ink), "the caret adds no pixels beside the text");
    }

    [Fact]
    public void AShiftSelectionPaintsItsHighlight()
    {
        using var host = Open();
        host.Step(0);
        Focus(host);
        var window = host.Window.Id;
        var injector = host.Platform.Injector;
        injector.Text(window, "Ada Lovelace");
        injector.KeyPress(window, Key.Home);
        host.Step(0);
        Assert.Equal(0, Count(host.CaptureRasterized(), SelectionBlue));

        injector.Key(window, Key.LeftShift, true);
        for (var i = 0; i < 3; i++)
        {
            injector.KeyPress(window, Key.ArrowRight);
        }

        injector.Key(window, Key.LeftShift, false);
        host.Step(0);
        Assert.Equal("Ada", host.Windows[0].Screen.Interactive!.GetSelectedText());
        var highlight = Count(host.CaptureRasterized(), SelectionBlue);
        Assert.True(highlight > 100, $"{highlight} highlight pixels for three selected characters");
    }
}
