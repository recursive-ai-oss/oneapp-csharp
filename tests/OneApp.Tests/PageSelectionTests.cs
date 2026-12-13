using OneApp.Rendering;
using OnePlatform;
using OneRender.Interaction;
using KeyModifiers = OneRender.Interaction.KeyModifiers;
using Xunit;

namespace OneApp.Tests;

/// <summary>
/// Selecting page text with the pointer and copying it, in an app window on the headless backend: the pointer and keys are injected the way a
/// device sends them, and the selection, the clipboard and the captured pixels are read back.
/// </summary>
public sealed class PageSelectionTests
{
    private const string Page = "<body style='margin:0;background:#fff;font:16px/20px sans-serif;color:#000'>"
        + "<p id='a' style='margin:0;padding:10px 0 0 10px'>First paragraph here.</p>"
        + "<p id='b' style='margin:0;padding:10px 0 0 10px'>Second paragraph there.</p>"
        + "<div id='bar' style='padding:10px'><button id='btn'>Toolbar button</button></div>"
        + "<p id='c' style='margin:0;padding:10px 0 0 10px'>Third paragraph ends it.</p>"
        + "<input id='field' value='typed value' style='position:absolute;left:300px;top:10px;width:160px'>"
        + "<div id='edit' contenteditable='true' style='position:absolute;left:300px;top:60px;width:160px;height:30px;border:1px solid #888'>editable text</div>"
        + "</body>";

    private static AppHost Open(string html = Page) =>
        AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 520, Height = 260 });

    private static InputInjector Input(AppHost host) => host.Platform.Injector;

    private static (float X, float Y, float W, float H) Box(AppHost host, string id) => host.BoundsOf(id)!.Value;

    private static void Move(AppHost host, float x, float y)
    {
        Input(host).PointerMove(host.Window.Id, x, y);
        host.Step(0);
    }

    private static void Button(AppHost host, bool down)
    {
        Input(host).PointerButton(host.Window.Id, MouseButton.Left, down);
        host.Step(0);
    }

    private static void Click(AppHost host, float x, float y, int times = 1)
    {
        Move(host, x, y);
        for (var i = 0; i < times; i++)
        {
            Button(host, true);
            Button(host, false);
        }
    }

    private static void Drag(AppHost host, float x0, float y0, float x1, float y1)
    {
        Move(host, x0, y0);
        Button(host, true);
        const int steps = 6;
        for (var i = 1; i <= steps; i++)
        {
            Move(host, x0 + ((x1 - x0) * i / steps), y0 + ((y1 - y0) * i / steps));
        }

        Button(host, false);
    }

    private static void Chord(AppHost host, Key modifier, Key key)
    {
        var input = Input(host);
        input.Key(host.Window.Id, modifier, true);
        input.KeyPress(host.Window.Id, key);
        input.Key(host.Window.Id, modifier, false);
        host.Step(0);
    }

    private static Key CommandKey => OperatingSystem.IsMacOS() ? Key.LeftMeta : Key.LeftControl;

    private static string Selected(AppHost host) => host.Windows[0].SelectedText;

    private static float MidY(AppHost host, string id)
    {
        var b = Box(host, id);
        return b.Y + 10 + 10;
    }

    // From just inside the left edge of one paragraph's text to just inside the right end of another's.
    private static (float X0, float Y0, float X1, float Y1) Across(AppHost host, string from, string to)
    {
        var a = Box(host, from);
        var b = Box(host, to);
        return (a.X + 11, a.Y + 20, b.X + b.W - 1, b.Y + 20);
    }

    private static int Highlight(CapturedFrame f, float fromY = 0, float toY = float.MaxValue)
    {
        var n = 0;
        for (var i = 0; i + 3 < f.Rgba.Length; i += 4)
        {
            var row = i / 4 / f.Width;
            if (row < fromY || row >= toY)
            {
                continue;
            }

            // Selection blue over white is a light blue (more blue than red); white, grey text and its edges have equal channels.
            if (f.Rgba[i + 2] >= 200 && f.Rgba[i + 2] - f.Rgba[i] >= 30 && f.Rgba[i + 1] > f.Rgba[i])
            {
                n++;
            }
        }

        return n;
    }

    [Fact]
    public void DraggingAcrossTwoParagraphsSelectsTheirText()
    {
        using var host = Open();
        host.Step(0);
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        Assert.Equal("First paragraph here.\n\nSecond paragraph there.", Selected(host));
    }

    [Fact]
    public void DraggingBackwardsSelectsTheSameText()
    {
        using var host = Open();
        host.Step(0);
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x1, y1, x0, y0);
        Assert.Equal("First paragraph here.\n\nSecond paragraph there.", Selected(host));
    }

    [Fact]
    public void DraggingWithinALineSelectsPartOfIt()
    {
        using var host = Open();
        host.Step(0);
        var page = host.Windows[0].Screen.Interactive!;
        var text = page.FindElement("a").FirstChild;
        var rects = new OneRender.Layout.Rect[4];
        // "paragraph" is characters 6 to 15 of "First paragraph here."
        Assert.Equal(1, page.Layout.GetRangeClientRects(text, 6, text, 15, rects));
        var y = rects[0].Y + 10;
        Drag(host, (float)rects[0].X + 1, (float)y, (float)(rects[0].X + rects[0].Width) - 1, (float)y);
        Assert.Equal("paragraph", Selected(host));
    }

    [Fact]
    public void DoubleClickSelectsAWord()
    {
        using var host = Open();
        host.Step(0);
        var page = host.Windows[0].Screen.Interactive!;
        var text = page.FindElement("a").FirstChild;
        var rects = new OneRender.Layout.Rect[4];
        page.Layout.GetRangeClientRects(text, 6, text, 15, rects);
        Click(host, (float)(rects[0].X + (rects[0].Width / 2)), (float)(rects[0].Y + 10), times: 2);
        Assert.Equal("paragraph", Selected(host));
    }

    [Fact]
    public void TripleClickSelectsTheParagraph()
    {
        using var host = Open();
        host.Step(0);
        var a = Box(host, "b");
        Click(host, a.X + 40, a.Y + 20, times: 3);
        Assert.Equal("Second paragraph there.", Selected(host));
    }

    [Fact]
    public void ShiftClickExtendsTheSelection()
    {
        using var host = Open();
        host.Step(0);
        var a = Box(host, "a");
        var b = Box(host, "b");
        Click(host, a.X + 11, a.Y + 20);
        var input = Input(host);
        input.Key(host.Window.Id, Key.LeftShift, true);
        Click(host, b.X + b.W - 1, b.Y + 20);
        input.Key(host.Window.Id, Key.LeftShift, false);
        host.Step(0);
        Assert.Equal("First paragraph here.\n\nSecond paragraph there.", Selected(host));
    }

    [Fact]
    public void AClickOnBlankSpaceClearsTheSelection()
    {
        using var host = Open();
        host.Step(0);
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        Assert.NotEqual("", Selected(host));
        Click(host, 480, 230);
        Assert.Equal("", Selected(host));
    }

    [Fact]
    public void AClickOnTextCollapsesTheSelection()
    {
        using var host = Open();
        host.Step(0);
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        var c = Box(host, "c");
        Click(host, c.X + 40, c.Y + 20);
        Assert.Equal("", Selected(host));
    }

    [Fact]
    public void AButtonsLabelIsSelectedWithTheTextAroundIt()
    {
        using var host = Open();
        host.Step(0);
        var (x0, y0, x1, y1) = Across(host, "b", "c");
        Drag(host, x0, y0, x1, y1);
        Assert.Equal("Second paragraph there.\n\nToolbar button\nThird paragraph ends it.", Selected(host));
    }

    [Fact]
    public void StartingAPressInAButtonSelectsNothingAndKeepsWhatWasSelected()
    {
        using var host = Open();
        host.Step(0);
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        var btn = Box(host, "btn");
        Drag(host, btn.X + 5, btn.Y + 10, btn.X + btn.W - 5, btn.Y + 10);
        Assert.Equal("First paragraph here.\n\nSecond paragraph there.", Selected(host));
    }

    [Fact]
    public void SelectAllSkipsTheInternalsOfFormControls()
    {
        using var host = Open("<body style='margin:0;font:16px/20px sans-serif'><p>One</p><select><option>No</option></select><textarea>no</textarea><p>Two</p></body>");
        host.Step(0);
        Click(host, 400, 200);
        Chord(host, CommandKey, Key.A);
        Assert.Equal("One\n\nTwo", Selected(host));
    }

    [Fact]
    public void AFieldKeepsItsOwnSelectionAndTakesThePageSelectionWithIt()
    {
        using var host = Open();
        host.Step(0);
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        var f = Box(host, "field");
        Click(host, f.X + 20, f.Y + (f.H / 2));
        Assert.Equal("", Selected(host));
        Chord(host, CommandKey, Key.A);
        var page = host.Windows[0].Screen.Interactive!;
        Assert.Equal("typed value", page.GetSelectedText());
        Assert.Equal("", Selected(host));
        Assert.Null(host.Windows[0].Screen.Overlay);
    }

    [Fact]
    public void AnEditableHostIsNotSelectedByThePageSelection()
    {
        using var host = Open();
        host.Step(0);
        var e = Box(host, "edit");
        Click(host, e.X + 20, e.Y + 10);
        Input(host).Text(host.Window.Id, "X");
        host.Step(0);
        Assert.Contains("X", host.Windows[0].Screen.TextOf("edit"));
        Assert.Null(host.Windows[0].Screen.Overlay);
    }

    [Fact]
    public void CopyPutsTheSelectedTextOnTheClipboard()
    {
        using var host = Open();
        host.Step(0);
        host.Platform.Clipboard.SetText("old");
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        Assert.Equal("old", host.Platform.Clipboard.GetText());
        Chord(host, CommandKey, Key.C);
        Assert.Equal("First paragraph here.\n\nSecond paragraph there.", host.Platform.Clipboard.GetText());
    }

    [Fact]
    public void ACopyListenerSeesTheEventAndCanCancelTheCopy()
    {
        var copies = 0;
        var cancel = false;
        using var host = AppHost.Create(new AppOptions(Page)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 520,
            Height = 260,
            Setup = page => page.Events.AddEventListener(page.DocumentTarget, "copy", e =>
            {
                copies++;
                if (cancel)
                {
                    e.PreventDefault();
                }
            }),
        });
        host.Step(0);
        host.Platform.Clipboard.SetText("old");
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        cancel = true;
        Chord(host, CommandKey, Key.C);
        Assert.Equal(1, copies);
        Assert.Equal("old", host.Platform.Clipboard.GetText());
        cancel = false;
        Chord(host, CommandKey, Key.C);
        Assert.Equal(2, copies);
        Assert.Equal("First paragraph here.\n\nSecond paragraph there.", host.Platform.Clipboard.GetText());
    }

    [Fact]
    public void CopyInAFieldCopiesTheFieldsSelection()
    {
        using var host = Open();
        host.Step(0);
        var f = Box(host, "field");
        Click(host, f.X + 20, f.Y + (f.H / 2));
        Chord(host, CommandKey, Key.A);
        Chord(host, CommandKey, Key.C);
        Assert.Equal("typed value", host.Platform.Clipboard.GetText());
    }

    [Theory]
    [InlineData("c", KeyModifiers.Control, false, true)]
    [InlineData("C", KeyModifiers.Control, false, true)]
    [InlineData("c", KeyModifiers.Meta, false, false)]
    [InlineData("c", KeyModifiers.Meta, true, true)]
    [InlineData("c", KeyModifiers.Control, true, false)]
    [InlineData("c", KeyModifiers.Control | KeyModifiers.Shift, false, false)]
    [InlineData("c", KeyModifiers.None, false, false)]
    [InlineData("x", KeyModifiers.Control, false, false)]
    public void TheCopyShortcutIsCtrlCOrCmdCOnMac(string key, KeyModifiers modifiers, bool mac, bool expected) =>
        Assert.Equal(expected, PageScreen.IsCopyChord(key, modifiers, mac));

    [Fact]
    public void TheSelectionIsPaintedAndGoesWhenCleared()
    {
        using var host = Open();
        host.Step(0);
        Assert.Equal(0, Highlight(host.CaptureRasterized()));
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        var painted = Highlight(host.CaptureRasterized());
        Assert.True(painted > 1500, $"{painted} highlight pixels for two selected lines");
        Click(host, 480, 230);
        Assert.Equal(0, Highlight(host.CaptureRasterized()));
    }

    [Fact]
    public void TheSelectionIsPaintedOnTheGpuToo()
    {
        using var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = true, Width = 520, Height = 260 });
        host.Step(0);
        Assert.SkipWhen(host.GpuUnavailable is not null, "no GPU device: " + host.GpuUnavailable);
        Assert.Equal(0, Highlight(host.MainWindow.CaptureGpu()));
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        var painted = Highlight(host.MainWindow.CaptureGpu());
        Assert.True(painted > 1500, $"{painted} highlight pixels on the GPU for two selected lines");
        Click(host, 480, 230);
        Assert.Equal(0, Highlight(host.MainWindow.CaptureGpu()));
    }

    [Fact]
    public void TheHighlightStaysInsideAScrollingBox()
    {
        const string html = "<body style='margin:0;font:16px/20px sans-serif'>"
            + "<div id='box' style='width:200px;height:40px;overflow:auto'><p style='margin:0'>one one one one one one</p><p style='margin:0'>two</p><p style='margin:0'>three</p><p style='margin:0'>four</p></div>"
            + "<p id='after' style='margin:0'>after the box</p></body>";
        using var host = Open(html);
        host.Step(0);
        Click(host, 400, 200);
        Chord(host, CommandKey, Key.A);
        var screen = host.Windows[0].Screen;
        Assert.Contains("four", screen.SelectedText());
        var box = Box(host, "box");
        var frame = host.CaptureRasterized();
        // The text scrolled out of the box is not drawn: the rows between the box's end and the next line hold only that line's highlight, and the
        // rows after it are empty again.
        Assert.True(Highlight(frame, box.Y, box.Y + box.H) > 0, "the visible lines of the box are highlighted");
        Assert.Equal(0, Highlight(frame, box.Y + box.H + 40, 260));
    }

    [Fact]
    public void NormalTextShowsTheTextCursor()
    {
        using var host = Open();
        host.Step(0);
        var a = Box(host, "a");
        Move(host, a.X + 30, a.Y + 20);
        Assert.Equal(OnePlatform.SystemCursor.Text, host.Window.Cursor);
        var btn = Box(host, "btn");
        Move(host, btn.X + 10, btn.Y + 10);
        Assert.NotEqual(OnePlatform.SystemCursor.Text, host.Window.Cursor);
    }

    [Fact]
    public void WordsAreTheRunsOfLettersDigitsAndApostrophes()
    {
        Assert.Equal((0, 5), PageScreen.WordAt("hello world", 2));
        Assert.Equal((0, 5), PageScreen.WordAt("hello world", 5));
        Assert.Equal((6, 11), PageScreen.WordAt("hello world", 6));
        Assert.Equal((0, 5), PageScreen.WordAt("don't go", 2));
        Assert.Equal((0, 5), PageScreen.WordAt("don't go", 4)) ;
        Assert.Equal((6, 8), PageScreen.WordAt("don't go", 7));
        Assert.Equal((6, 7), PageScreen.WordAt("hello, world", 6));
        // As Chrome 155 selects on a double click: a full stop joins digits but not letters (so a host name is cut at its dots), and an apostrophe joins letters.
        Assert.Equal((7, 14), PageScreen.WordAt("person@example.com", 10));
        Assert.Equal((15, 18), PageScreen.WordAt("person@example.com", 16));
        Assert.Equal((0, 6), PageScreen.WordAt("person@example.com", 3));
        Assert.Equal((0, 4), PageScreen.WordAt("3.14 pi", 1));
        Assert.Equal((0, 6), PageScreen.WordAt("v1.2.3 beta", 3));
        Assert.Equal((0, 5), PageScreen.WordAt("1,000 a,b", 3));
        Assert.Equal((0, 3), PageScreen.WordAt("end. next", 1));
        // Japanese is cut where the writing system changes.
        Assert.Equal((0, 3), PageScreen.WordAt("日本語を話す人", 1));
        Assert.Equal((3, 4), PageScreen.WordAt("日本語を話す人", 3));
    }

    [Fact]
    public void UserSelectNoneTextIsNotSelectedAndAPressInsideSelectsNothing()
    {
        using var host = Open("<body style='margin:0;font:16px/20px sans-serif'><p id='p1'>alpha</p><p id='nope' style='user-select:none'>hidden</p><p id='p3'>gamma</p></body>");
        host.Step(0);
        var p1 = Box(host, "p1");
        var p3 = Box(host, "p3");
        Drag(host, p1.X + 1, p1.Y + 10, p3.X + p3.W - 1, p3.Y + 10);
        Assert.Equal("alpha\n\ngamma", Selected(host));
        var nope = Box(host, "nope");
        Click(host, 500, 250);
        Drag(host, nope.X + 1, nope.Y + 10, nope.X + 30, nope.Y + 10);
        Assert.Equal("", Selected(host));
    }

    [Fact]
    public void UserSelectAllSelectsTheWholeElementOnAClick()
    {
        using var host = Open("<body style='margin:0;font:16px/20px sans-serif'><p id='whole' style='user-select:all'>all of this <b>goes</b></p><p>other</p></body>");
        host.Step(0);
        var whole = Box(host, "whole");
        Click(host, whole.X + 5, whole.Y + 10);
        Assert.Equal("all of this goes", Selected(host));
    }

    // Three lines: text before, an `all` element, text after. Each line is a block so a drag moves cleanly between them.
    private const string AllPage = "<body style='margin:0;font:16px/20px sans-serif'>"
        + "<p id='before' style='margin:0'>alpha bravo charlie</p>"
        + "<p id='all' style='margin:0;user-select:all'>one two three</p>"
        + "<p id='after' style='margin:0'>delta echo foxtrot</p></body>";

    [Fact]
    public void DraggingIntoAnAllElementFromBeforeSelectsItWhole()
    {
        using var host = Open(AllPage);
        host.Step(0);
        var (b, a) = (Box(host, "before"), Box(host, "all"));
        Drag(host, b.X + 1, b.Y + 10, a.X + 38, a.Y + 10);   // ends in the middle of "two"
        Assert.Equal("alpha bravo charlie\n\none two three", Selected(host));
    }

    [Fact]
    public void DraggingIntoAnAllElementFromAfterSelectsItWhole()
    {
        using var host = Open(AllPage);
        host.Step(0);
        var (a, f) = (Box(host, "all"), Box(host, "after"));
        Drag(host, f.X + 60, f.Y + 10, a.X + 38, a.Y + 10);
        Assert.StartsWith("one two three\n\ndelta ", Selected(host));
        Assert.DoesNotContain("foxtrot", Selected(host));
    }

    [Fact]
    public void ShiftClickIntoAnAllElementIncludesItWhole()
    {
        using var host = Open(AllPage);
        host.Step(0);
        var (b, a) = (Box(host, "before"), Box(host, "all"));
        Click(host, b.X + 1, b.Y + 10);
        var input = Input(host);
        input.Key(host.Window.Id, Key.LeftShift, true);
        Click(host, a.X + 38, a.Y + 10);
        input.Key(host.Window.Id, Key.LeftShift, false);
        host.Step(0);
        Assert.Equal("alpha bravo charlie\n\none two three", Selected(host));
    }

    [Fact]
    public void ADragStartingInsideAnAllElementKeepsItWholeAndLeavesForward()
    {
        using var host = Open(AllPage);
        host.Step(0);
        var (a, f) = (Box(host, "all"), Box(host, "after"));
        Drag(host, a.X + 38, a.Y + 10, f.X + 55, f.Y + 10);
        var text = Selected(host);
        Assert.StartsWith("one two three\n\ndelta ", text);
        Assert.DoesNotContain("foxtrot", text);
    }

    [Fact]
    public void ADragStartingInsideAnAllElementKeepsItWholeAndLeavesBackward()
    {
        using var host = Open(AllPage);
        host.Step(0);
        var (b, a) = (Box(host, "before"), Box(host, "all"));
        Drag(host, a.X + 38, a.Y + 10, b.X + 50, b.Y + 10);
        var text = Selected(host);
        Assert.EndsWith("\n\none two three", text);
        Assert.Contains("charlie\n\none two three", text);
        Assert.DoesNotContain("delta", text);
    }

    [Fact]
    public void UserSelectAutoTakesTheParentsValueAndTextOverridesNone()
    {
        using var host = Open("<body style='margin:0;font:16px/20px sans-serif'><div style='user-select:none'><p id='inherits'>no</p><p id='opts' style='user-select:text'>yes</p><p id='auto' style='user-select:auto'>auto no</p></div></body>");
        host.Step(0);
        var inherits = Box(host, "inherits");
        var opts = Box(host, "opts");
        var auto = Box(host, "auto");
        Drag(host, inherits.X + 1, inherits.Y + 10, inherits.X + 20, inherits.Y + 10);
        Assert.Equal("", Selected(host));
        Drag(host, opts.X + 1, opts.Y + 10, opts.X + opts.W - 1, opts.Y + 10);
        Assert.Equal("yes", Selected(host));
        Click(host, 500, 250);
        Drag(host, auto.X + 1, auto.Y + 10, auto.X + 30, auto.Y + 10);
        Assert.Equal("", Selected(host));
    }

    [Fact]
    public void AutoCursorIsTheArrowOverUserSelectNoneText()
    {
        using var host = Open("<body style='margin:0;font:16px/20px sans-serif'><p id='nope' style='user-select:none'>hidden words</p><p id='yes'>plain words</p><p id='own' style='user-select:none;cursor:text'>own cursor</p></body>");
        host.Step(0);
        var nope = Box(host, "nope");
        Move(host, nope.X + 20, nope.Y + 10);
        Assert.Equal(OnePlatform.SystemCursor.Default, host.Window.Cursor);
        var yes = Box(host, "yes");
        Move(host, yes.X + 20, yes.Y + 10);
        Assert.Equal(OnePlatform.SystemCursor.Text, host.Window.Cursor);
        var own = Box(host, "own");
        Move(host, own.X + 20, own.Y + 10);
        Assert.Equal(OnePlatform.SystemCursor.Text, host.Window.Cursor);
    }

    // ---- ::selection ---------------------------------------------------------------------------------------------------------------

    private static (byte R, byte G, byte B) PixelAt(CapturedFrame f, int x, int y)
    {
        var i = ((y * f.Width) + x) * 4;
        return (f.Rgba[i], f.Rgba[i + 1], f.Rgba[i + 2]);
    }

    private static int Count(CapturedFrame f, Func<(byte R, byte G, byte B), bool> match)
    {
        var n = 0;
        for (var i = 0; i + 3 < f.Rgba.Length; i += 4)
        {
            if (match((f.Rgba[i], f.Rgba[i + 1], f.Rgba[i + 2])))
            {
                n++;
            }
        }

        return n;
    }

    [Fact]
    public void ASelectionWithoutARuleIsTheEnginesBlueWithWhiteGlyphs()
    {
        using var host = Open();
        host.Step(0);
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        var frame = host.CaptureRasterized();
        var a = Box(host, "a");
        Assert.True(Count(frame, p => p is { R: 51, G: 103, B: 209 }) > 1500, "the engine's default fill");
        // White glyphs on the fill: inside the first line there are white pixels that the page's white background does not explain.
        var white = 0;
        for (var x = (int)a.X + 10; x < (int)a.X + 120; x++)
        {
            if (PixelAt(frame, x, (int)a.Y + 17) is { R: > 240, G: > 240, B: > 240 })
            {
                white++;
            }
        }

        Assert.True(white > 0, "the selected glyphs are drawn white");
    }

    [Fact]
    public void AnAuthorsSelectionColoursAppear()
    {
        const string html = "<body style='margin:0;background:#fff;font:16px/20px sans-serif;color:#000'>"
            + "<style>::selection { color: gold; background-color: red }</style>"
            + "<p id='a' style='margin:0;padding:10px 0 0 10px'>First paragraph here.</p>"
            + "<p id='b' style='margin:0;padding:10px 0 0 10px'>Second paragraph there.</p></body>";
        using var host = Open(html);
        host.Step(0);
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        var frame = host.CaptureRasterized();
        Assert.True(Count(frame, p => p is { R: 255, G: 0, B: 0 }) > 1500, "the red fill");
        Assert.True(Count(frame, p => p is { R: 255, G: > 200, B: < 40 }) > 50, "the gold glyphs");
        Assert.Equal(0, Highlight(frame));
        Click(host, 480, 230);
        Assert.Equal(0, Count(host.CaptureRasterized(), p => p is { R: 255, G: 0, B: 0 }));
    }

    [Fact]
    public void FindHidesThePageSelectionHighlightAndClosingItBringsItBack()
    {
        using var host = Open();
        host.Step(0);
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        var screen = host.Windows[0].Screen;
        Assert.True(Highlight(host.CaptureRasterized()) > 1500);
        Assert.True(screen.Find("Third") > 0);
        Assert.Equal(0, Highlight(host.CaptureRasterized(), 0, 60));
        screen.ClearFind();
        Drag(host, x0, y0, x1, y1);
        Assert.True(Highlight(host.CaptureRasterized()) > 1500);
    }

    [Fact]
    public void TouchHandlesStillDrawOverASelectedWord()
    {
        double t = 0;
        using var host = Open();
        host.TimeSource = () => t;
        host.Step(0);
        var a = Box(host, "a");
        var id = host.Window.Id;
        Input(host).TouchDown(id, 1, a.X + 30, a.Y + 15);
        host.Step(0);
        t += 650;
        host.Step(0);
        Input(host).TouchUp(id, 1, a.X + 30, a.Y + 15);
        host.Step(0);
        host.Step(0);
        var screen = host.Windows[0].Screen;
        Assert.True(screen.TouchSelectionActive);
        Assert.NotNull(screen.Overlay);
        Assert.True(Highlight(host.CaptureRasterized()) > 100, "the selected word is filled");
    }

    // ---- scrollbars ----------------------------------------------------------------------------------------------------------------

    private const string Scrolling = "<body style='margin:0;background:#fff;font:16px/20px sans-serif;color:#000;height:1200px'>"
        + "<p id='a' style='margin:0;padding:10px 0 0 10px;width:250px'>First paragraph here.</p>"
        + "<p id='b' style='margin:0;padding:10px 0 0 10px;width:250px'>Second paragraph there.</p>"
        + "<div id='sc' style='position:absolute;left:280px;top:10px;width:200px;height:120px;overflow:auto;border:1px solid #888'>"
        + "<p id='in' style='margin:0;height:600px;width:170px'>Inside the scroller, selectable text.</p></div>"
        + "</body>";

    private static double DocumentTop(AppHost host) => host.Page!.Layout.ScrollTop(host.Page.Page.Document.Root.QuerySelector("html"));

    private static double ScrollerTop(AppHost host) => host.Page!.Layout.ScrollTop(host.Page.FindElement("sc"));

    private static void SelectParagraphs(AppHost host)
    {
        var (x0, y0, x1, y1) = Across(host, "a", "b");
        Drag(host, x0, y0, x1, y1);
        Assert.Equal("First paragraph here.\n\nSecond paragraph there.", Selected(host));
    }

    public static TheoryData<string> ScrollbarSpots => new() { "document thumb", "document track", "scroller thumb", "scroller track" };

    [Theory]
    [MemberData(nameof(ScrollbarSpots))]
    public void PressingAndDraggingAScrollbarLeavesTheSelectionAlone(string spot)
    {
        using var host = Open(Scrolling);
        host.Step(0);
        SelectParagraphs(host);
        var before = Selected(host);
        var sc = Box(host, "sc");
        var document = spot.StartsWith("document");
        var thumb = spot.EndsWith("thumb");
        // The vertical scrollbar is 15 px wide at the right edge: the thumb sits at the top of the track, the empty track below it.
        var x = document ? 512f : sc.X + sc.W - 8;
        var top = document ? 0f : sc.Y;
        var height = document ? 260f : sc.H;
        var y = thumb ? top + 40 : top + height - 20;
        var scrolled = document ? (Func<double>)(() => DocumentTop(host)) : () => ScrollerTop(host);
        Assert.Equal(0, scrolled());

        Drag(host, x, y, x, y + (thumb ? 30 : 0));
        Assert.Equal(before, Selected(host));
        Assert.True(scrolled() > 0, "the scrollbar did not scroll");

        // Dragging on from the thumb over text must not extend a selection either.
        Move(host, x, y);
        Button(host, true);
        Move(host, 20, 30);
        Button(host, false);
        Assert.Equal(before, Selected(host));
    }

    [Theory]
    [MemberData(nameof(ScrollbarSpots))]
    public void PressingAScrollbarSelectsNothing(string spot)
    {
        using var host = Open(Scrolling);
        host.Step(0);
        var sc = Box(host, "sc");
        var document = spot.StartsWith("document");
        var x = document ? 512f : sc.X + sc.W - 8;
        var y = (document ? 0f : sc.Y) + (spot.EndsWith("thumb") ? 40 : (document ? 260f : sc.H) - 20);
        Drag(host, x, y, 20, 30);
        Assert.Equal("", Selected(host));
    }

    [Fact]
    public void PressingTextInsideAScrollerStillSelects()
    {
        using var host = Open(Scrolling);
        host.Step(0);
        var sc = Box(host, "sc");
        Drag(host, sc.X + 3, sc.Y + 10, sc.X + 150, sc.Y + 10);
        Assert.NotEqual("", Selected(host));
    }
}
