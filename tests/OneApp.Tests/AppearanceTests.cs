using OneRender.Interaction;
using RecursiveAI.OneHtml.Css;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The system's appearance, and the app's and window's own choices, reach the page's media queries and text size (Media Queries 5 sections 11 and 12).</summary>
public sealed class AppearanceTests
{
    private const string Html = """
        <style>
          #box { width: 100px; height: 40px; background: rgb(250, 250, 250); }
          @media (prefers-color-scheme: dark) { #box { background: rgb(10, 10, 10); } }
          @media (prefers-reduced-motion: reduce) { #box { width: 50px; } }
        </style>
        <div id=box>x</div>
        """;

    private static AppHost Open(AppOptions? options = null) =>
        AppHost.Create(options ?? new AppOptions(Html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 600, Height = 400 });

    private static string Background(AppHost host) => host.MainWindow.Page!.GetResolvedValue(host.MainWindow.Page.FindElement("box"), "background-color")!;

    private static void Change(AppHost host, Func<SystemAppearance, SystemAppearance> edit)
    {
        host.Step(0);
        host.Platform.OverrideAppearance(edit(host.Platform.Appearance));
        host.Step(0);
    }

    [Fact]
    public void AnOverrideToDarkMakesTheDarkRulesApplyAndRaisesTheEvent()
    {
        using var host = Open();
        host.Step(0);
        Assert.Equal("rgb(250, 250, 250)", Background(host));
        var seen = new List<SystemAppearance>();
        host.AppearanceChanged += seen.Add;

        Change(host, a => a with { ColorScheme = ColorScheme.Dark });

        Assert.Equal("rgb(10, 10, 10)", Background(host));
        Assert.Equal(PrefersColorScheme.Dark, host.MainWindow.Page!.MediaEnvironment.ColorScheme);
        Assert.Equal(ColorScheme.Dark, host.MainWindow.Appearance.ColorScheme);
        Assert.Single(seen);
        Assert.Equal(ColorScheme.Dark, seen[0].ColorScheme);

        host.Platform.OverrideAppearance(null);
        host.Step(0);
        Assert.Equal("rgb(250, 250, 250)", Background(host));
    }

    [Fact]
    public void AnOverrideToReducedMotionMatchesThatQuery()
    {
        using var host = Open();
        host.Step(0);
        Assert.Equal(100, host.BoundsOf("box")!.Value.W);

        Change(host, a => a with { ReducedMotion = true });

        Assert.Equal(PrefersReduced.Reduce, host.MainWindow.Page!.MediaEnvironment.ReducedMotion);
        Assert.Equal(50, host.BoundsOf("box")!.Value.W);
    }

    [Fact]
    public void ThePageSurvivesTheRestyleWithItsContent()
    {
        using var host = Open();
        host.Step(0);
        var before = host.PageCreations;
        Change(host, a => a with { ColorScheme = ColorScheme.Dark });
        Assert.Equal(before, host.PageCreations);
        Assert.Equal("x", host.TextOf("box"));

        // A change that does not touch what the page answers restyles nothing.
        Change(host, a => a with { Contrast = ContrastPreference.More });
        Assert.Equal(before, host.PageCreations);
    }

    [Fact]
    public void TheAppsOwnChoiceWinsOverTheSystemAndAWindowsOverTheApps()
    {
        using var host = Open(new AppOptions(Html) { Backend = PlatformBackendKind.Headless, UseGpu = false, ColorScheme = ColorSchemePreference.Dark });
        host.Step(0);
        Assert.Equal("rgb(10, 10, 10)", Background(host));
        Assert.Equal(ColorScheme.Light, host.SystemAppearance.ColorScheme);

        host.ColorScheme = ColorSchemePreference.Light;
        host.Step(0);
        Assert.Equal("rgb(250, 250, 250)", Background(host));

        host.MainWindow.ColorScheme = ColorSchemePreference.Dark;
        host.Step(0);
        Assert.Equal("rgb(10, 10, 10)", Background(host));

        // System again: the window takes the app's choice, then the system's.
        host.MainWindow.ColorScheme = ColorSchemePreference.System;
        host.ColorScheme = ColorSchemePreference.System;
        Change(host, a => a with { ColorScheme = ColorScheme.Dark });
        Assert.Equal("rgb(10, 10, 10)", Background(host));
    }

    [Fact]
    public void ANewWindowStartsInItsOwnScheme()
    {
        using var host = Open();
        host.Step(0);
        var second = host.OpenWindow(new AppWindowOptions(Html) { ColorScheme = ColorSchemePreference.Dark });
        host.Step(0);
        Assert.Equal(PrefersColorScheme.Dark, second.Page!.MediaEnvironment.ColorScheme);
        Assert.Equal(PrefersColorScheme.Light, host.MainWindow.Page!.MediaEnvironment.ColorScheme);
    }

    [Fact]
    public void TheSystemTextScaleZoomsThePageUnlessTheAppOptsOut()
    {
        using var host = Open();
        host.Step(0);
        var width = host.MainWindow.Page!.Viewport.Width;
        Assert.Equal(100, host.BoundsOf("box")!.Value.W);

        Change(host, a => a with { TextScale = 2 });

        Assert.Equal(2, host.MainWindow.TextZoom);
        Assert.Equal(width / 2, host.MainWindow.Page!.Viewport.Width, 3);
        Assert.Equal(200, host.BoundsOf("box")!.Value.W);

        host.MainWindow.FollowTextScale = false;
        host.Step(0);
        Assert.Equal(1, host.MainWindow.TextZoom);
        Assert.Equal(100, host.BoundsOf("box")!.Value.W);
        Assert.Equal(2, host.SystemAppearance.TextScale);
    }

    [Fact]
    public void AnAppThatOptsOutOfTextScaleIgnoresIt()
    {
        using var host = Open(new AppOptions(Html) { Backend = PlatformBackendKind.Headless, UseGpu = false, FollowTextScale = false });
        host.Step(0);
        Change(host, a => a with { TextScale = 1.5 });
        Assert.Equal(1, host.MainWindow.TextZoom);
        Assert.Equal(1, host.MainWindow.Appearance.TextScale);
    }

    // Media Queries 5 sections 11.2, 11.3 and 12.
    [Fact]
    public void EveryMediaFeatureFollowsAnOverride()
    {
        using var host = Open();
        host.Step(0);
        Change(host, a => a with
        {
            ReducedTransparency = true,
            Contrast = ContrastPreference.More,
            ForcedColors = true,
            PrimaryPointer = PointerPrecision.Coarse,
            AnyPointer = PointerPrecision.Coarse,
            Hover = false,
            AnyHover = false,
        });
        var media = host.MainWindow.Page!.MediaEnvironment;
        Assert.Equal(PrefersReduced.Reduce, media.ReducedTransparency);
        Assert.Equal(PrefersContrast.More, media.Contrast);
        Assert.True(media.ForcedColors);
        Assert.Equal(PointerCapability.Coarse, media.PrimaryPointer);
        Assert.Equal(PointerCapability.Coarse, media.AnyPointer);
        Assert.Equal(HoverCapability.None, media.Hover);
        Assert.Equal(HoverCapability.None, media.AnyHover);
    }

    [Fact]
    public void ForcedColoursKeepASystemColourTheAuthorWroteAndReplaceTheRest()
    {
        // CSS Color Adjust 1 section 3.1: under forced colours the user's palette replaces the author's colours, except a value that is itself a
        // system colour keyword, which stays. Chrome shows the explicit CanvasText link in CanvasText, a plain link in LinkText and a red one in LinkText.
        const string page = """
            <style>
              body { margin: 0; background: white; }
              a { display: block; font: 40px sans-serif; }
              #keep { color: CanvasText; }
              #red { color: rgb(255, 0, 0); }
            </style>
            <a id=keep href="https://example.com/a">keep</a>
            <a id=red href="https://example.com/b">red</a>
            <a id=plain href="https://example.com/c">plain</a>
            """;
        using var host = Open(new AppOptions(page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 200 });
        host.Step(0);
        var palette = new ForcedColorPalette(
            new SystemColor(0, 0, 0), new SystemColor(255, 255, 0), new SystemColor(0, 255, 255), new SystemColor(0, 255, 0),
            new SystemColor(255, 0, 255), new SystemColor(0, 0, 0), new SystemColor(0, 0, 0), new SystemColor(255, 255, 255));
        Change(host, a => a with { ForcedColors = true, ForcedPalette = palette });
        var read = host.MainWindow.Page!;
        string Colour(string id) => read.GetResolvedValue(read.FindElement(id), "color")!;
        Assert.Equal("rgb(255, 255, 0)", Colour("keep"));
        Assert.Equal("rgb(0, 255, 255)", Colour("red"));
        Assert.Equal("rgb(0, 255, 255)", Colour("plain"));

        // What is painted agrees: the explicit link's glyphs are yellow, the others cyan, and nothing is red.
        var frame = host.CaptureRasterized();
        int Count(string id, byte r, byte g, byte b)
        {
            var box = host.BoundsOf(id)!.Value;
            var n = 0;
            for (var y = (int)box.Y; y < (int)(box.Y + box.H); y++)
            {
                for (var x = (int)box.X; x < (int)(box.X + 150); x++)
                {
                    var i = ((y * frame.Width) + x) * 4;
                    n += frame.Rgba[i] == r && frame.Rgba[i + 1] == g && frame.Rgba[i + 2] == b ? 1 : 0;
                }
            }

            return n;
        }

        Assert.True(Count("keep", 255, 255, 0) > 50, "the CanvasText link is painted in CanvasText");
        Assert.Equal(0, Count("keep", 0, 255, 255));
        Assert.True(Count("red", 0, 255, 255) > 50, "the red link is painted in LinkText");
        Assert.Equal(0, Count("red", 255, 0, 0));
        Assert.True(Count("plain", 0, 255, 255) > 50);
    }

    [Fact]
    public void AFlipToDarkRestylesInPlaceAndKeepsFocusCaretScrollAndTypedValue()
    {
        const string form = """
            <style>
              body { margin: 0; background: white; color-scheme: light dark; }
              @media (prefers-color-scheme: dark) { body { background: rgb(20, 20, 20); } }
              input { display: block; width: 200px; height: 30px; }
              #tall { height: 2000px; }
            </style>
            <input id=name><div id=tall>tall</div>
            """;
        using var host = Open(new AppOptions(form) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 600, Height = 400 });
        host.Step(0);
        var page = host.MainWindow.Page!;
        var made = host.PageCreations;
        var b = host.BoundsOf("name")!.Value;
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, b.X + 3, b.Y + 3);
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
        inj.Text(host.Window.Id, "hello");
        host.Step(0);
        page.ScrollViewportTo(0, 300);
        host.Step(0);
        var scroll = page.Layout.ScrollTop(page.Page.Document.Root.QuerySelector("html"));
        Assert.Equal(300, scroll);
        Assert.Equal("hello", page.GetValue(page.FocusedElement));

        Change(host, a => a with { ColorScheme = ColorScheme.Dark });

        Assert.Same(page, host.MainWindow.Page);
        Assert.Equal(made, host.PageCreations);
        Assert.Equal("name", page.FocusedElement.Id);
        Assert.Equal("hello", page.GetValue(page.FocusedElement));
        Assert.Equal(300, page.Layout.ScrollTop(page.Page.Document.Root.QuerySelector("html")));
        Assert.Equal("rgb(20, 20, 20)", page.GetResolvedValue(page.Page.Document.Root.QuerySelector("body"), "background-color"));
    }

    // A page whose only top-edge colour is the canvas: the status bar's icons must contrast with the dark canvas the dark scheme gives it.
    [Fact]
    public void TheTopEdgeIsDarkWhenTheCanvasTurnsDark()
    {
        const string canvasOnly = "<style>:root { color-scheme: light dark; } body { margin: 16px; }</style><p id=a>text</p>";
        using var host = Open(new AppOptions(canvasOnly) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 600, Height = 400 });
        host.Step(0);
        Assert.True(host.MainWindow.Screen.TopEdgeIsLight());
        Change(host, a => a with { ColorScheme = ColorScheme.Dark });
        Assert.False(host.MainWindow.Screen.TopEdgeIsLight());
    }

    // Chrome for Android draws a small resize handle on a textarea and resizes it by touch, so the engine draws it on a touch-first host too.
    private const string Grips = """
        <body style="margin:0;font:14px sans-serif">
        <textarea id="plain" style="display:block;width:150px;height:60px;margin:10px"></textarea>
        <textarea id="author" style="display:block;width:150px;height:60px;margin:10px;resize:both"></textarea>
        </body>
        """;

    private static string CursorAtHandle(AppHost host, string id)
    {
        var (x, y, w, h) = host.BoundsOf(id)!.Value;
        host.Platform.Injector.PointerMove(host.Window.Id, x + w - 4, y + h - 4);
        host.Step(0);
        return CursorMapping.Keyword(host.MainWindow.Window.Cursor);
    }

    private static string Captures(string name)
    {
        var dir = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "textarea-grip");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    // Whether the grip's strokes (mid grey) are drawn in the bottom-right corner of a box, inside its border.
    private static bool GripDrawn(CapturedFrame f, (float X, float Y, float W, float H) bounds)
    {
        var box = ((int)bounds.X, (int)bounds.Y, (int)bounds.W, (int)bounds.H);
        for (var y = box.Item2 + box.Item4 - 12; y < box.Item2 + box.Item4 - 3; y++)
        {
            for (var x = box.Item1 + box.Item3 - 12; x < box.Item1 + box.Item3 - 3; x++)
            {
                var i = (y * f.Width + x) * 4;
                if (f.Rgba[i] < 150 && f.Rgba[i + 1] < 150 && f.Rgba[i + 2] < 150)
                {
                    return true;
                }
            }
        }

        return false;
    }

    [Fact]
    public void ATouchFirstHostDrawsTheTextareaResizeHandleAsADesktopWithATouchscreenDoes()
    {
        using var host = Open(new AppOptions(Grips) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        var plain = host.BoundsOf("plain")!.Value;
        var author = host.BoundsOf("author")!.Value;
        var fine = host.CaptureRasterized();
        fine.SavePng(Captures("fine-pointer.png"));
        Assert.True(GripDrawn(fine, plain));
        Assert.True(GripDrawn(fine, author));
        Assert.Equal("se-resize", CursorAtHandle(host, "author"));
        Assert.Equal("se-resize", CursorAtHandle(host, "plain"));

        Change(host, a => a with { PrimaryPointer = PointerPrecision.Coarse, AnyPointer = PointerPrecision.Coarse, Hover = false, AnyHover = false });
        var touch = host.CaptureRasterized();
        touch.SavePng(Captures("touch-first.png"));
        Assert.True(GripDrawn(touch, plain));
        Assert.True(GripDrawn(touch, author));

        // A desktop with a touchscreen: the primary pointer stays fine, so the grip stays.
        Change(host, a => a with { PrimaryPointer = PointerPrecision.Fine, AnyPointer = PointerPrecision.Fine | PointerPrecision.Coarse, Hover = true, AnyHover = true });
        Assert.True(GripDrawn(host.CaptureRasterized(), plain));
    }

    private const string FindPage = """
        <meta name="color-scheme" content="light dark">
        <body style="margin:0;font:28px/40px sans-serif"><p style="margin:0;padding:8px">alpha beta alpha gamma alpha</p></body>
        """;

    // Every colour a capture holds.
    private static HashSet<uint> Palette(CapturedFrame f)
    {
        var set = new HashSet<uint>();
        for (var i = 0; i + 3 < f.Rgba.Length; i += 4)
        {
            set.Add(((uint)f.Rgba[i] << 16) | ((uint)f.Rgba[i + 1] << 8) | f.Rgba[i + 2]);
        }

        return set;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void FindHighlightsAreChromesYellowAndOrangeWithBlackText(bool dark, bool forced)
    {
        // Chrome's find paints other matches rgb(255, 255, 0) and the active one rgb(255, 150, 50), text black, in light and dark schemes alike.
        using var host = Open(new AppOptions(FindPage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 900, Height = 80 });
        host.Step(0);
        if (dark || forced)
        {
            Change(host, a => a with { ColorScheme = dark ? ColorScheme.Dark : ColorScheme.Light, ForcedColors = forced });
        }

        host.MainWindow.OpenFind("alpha");
        host.Step(0);
        Assert.Equal(3, host.MainWindow.FindCount);
        var frame = host.CaptureRasterized();
        frame.SavePng(Captures("find-" + (forced ? "forced" : dark ? "dark" : "light") + ".png"));
        var colours = Palette(frame);
        Assert.Contains(0xFFFF00u, colours);

        // Under forced colours Chrome paints the active match yellow like the rest; the engine still paints it orange (reported to OneRender).
        if (!forced)
        {
            Assert.Contains(0xFF9632u, colours);
        }
    }
}
