using OneApp;
using OneApp.Mobile;
using OnePlatform;
using OneRender.Interaction;
using OneRender.Tree;

namespace OneApp.Tests;

public sealed class TouchTests
{
    private sealed class Recorder : ITouchSurface
    {
        public readonly List<string> Log = [];
        public double Scrolled;
        public readonly List<(double X, double Y)> ScrollAt = [];
        public bool CanScroll = true;

        public bool TakeLongPress;

        public bool LongPress(double x, double y)
        {
            Log.Add("longpress");
            return TakeLongPress;
        }

        public void LongPressEnded(double x, double y) => Log.Add("longpress-end");

        public void Pointer(PointerAction action, int pointerId, double x, double y) => Log.Add(action.ToString());

        public bool Scroll(double x, double y, double dx, double dy)
        {
            Log.Add("scroll");
            ScrollAt.Add((x, y));
            if (!CanScroll)
            {
                return false;
            }

            Scrolled += dy;
            return true;
        }
    }

    [Fact]
    public void AFingerThatRestsForTheLongPressDelayIsALongPressTheSurfaceCanTake()
    {
        var r = new Recorder { TakeLongPress = true };
        var g = new TouchGestures(r) { LongPressMilliseconds = 500 };
        g.Down(1, 50, 50, 0);
        Assert.Equal(500, g.NextWake(0));
        g.Advance(499);
        Assert.DoesNotContain("longpress", r.Log);
        g.Advance(500);
        g.Move(1, 52, 51, 520);
        g.Up(1, 52, 51, 700);
        Assert.Equal(["Down", "longpress", "Cancel", "Leave", "longpress-end"], r.Log);
        Assert.Equal(double.PositiveInfinity, g.NextWake(700));
    }

    [Fact]
    public void ALongPressTheSurfaceDeclinesStaysAPlainTap()
    {
        var r = new Recorder { TakeLongPress = false };
        var g = new TouchGestures(r) { LongPressMilliseconds = 500 };
        g.Down(1, 50, 50, 0);
        g.Advance(600);
        g.Up(1, 50, 50, 650);
        Assert.Equal(["Down", "longpress", "Up", "Leave"], r.Log);
    }

    [Fact]
    public void MovingPastTheSlopBeforeTheDelayIsAScrollNotALongPress()
    {
        var r = new Recorder { TakeLongPress = true };
        var g = new TouchGestures(r) { LongPressMilliseconds = 500 };
        g.Down(1, 50, 50, 0);
        g.Move(1, 50, 80, 100);
        g.Advance(600);
        Assert.DoesNotContain("longpress", r.Log);
    }

    [Fact]
    public void ATapIsAPressAndReleaseAndTheHoverEnds()
    {
        var r = new Recorder();
        var g = new TouchGestures(r);
        g.Down(1, 50, 50, 0);
        g.Move(1, 53, 52, 20);
        g.Up(1, 53, 52, 40);
        Assert.Equal(["Down", "Move", "Up", "Leave"], r.Log);
    }

    [Fact]
    public void MovingPastTheSlopCancelsThePointerAndScrolls()
    {
        var r = new Recorder();
        var g = new TouchGestures(r);
        g.Down(1, 50, 200, 0);
        g.Move(1, 50, 150, 16);
        g.Move(1, 50, 120, 32);
        Assert.Equal(["Down", "Cancel", "Leave", "scroll", "scroll"], r.Log);
        Assert.Equal(80, r.Scrolled, 0.001);
    }

    [Fact]
    public void TheBoxThatScrollsIsTheOneWhereTheFingerLanded()
    {
        var r = new Recorder();
        var g = new TouchGestures(r);
        g.Down(1, 50, 400, 0);
        g.Move(1, 50, 300, 16);
        g.Move(1, 300, 50, 32);
        g.Up(1, 300, 50, 40);
        g.Advance(60);
        Assert.All(r.ScrollAt, p => Assert.Equal((50d, 400d), p));
    }

    [Fact]
    public void LiftingAMovingFingerFlingsAndTheFlingDecaysToAStop()
    {
        var r = new Recorder();
        var g = new TouchGestures(r);
        g.Down(1, 50, 400, 0);
        for (var i = 1; i <= 6; i++)
        {
            g.Move(1, 50, 400 - (i * 20), i * 16);
        }

        g.Up(1, 50, 280, 100);
        Assert.True(g.IsFlinging);
        var before = r.Scrolled;
        double now = 100;
        var steps = 0;
        while (g.IsFlinging && steps++ < 1000)
        {
            now += 16;
            g.Advance(now);
        }

        Assert.False(g.IsFlinging);
        // 1.25 px/ms decaying with a 325 ms constant travels about 400 px.
        Assert.InRange(r.Scrolled - before, 300, 500);
        Assert.InRange(now - 100, 800, 3000);
    }

    [Fact]
    public void AFlingStopsAtTheEndOfTheBoxAndAFingerThatRestedDoesNotFling()
    {
        var r = new Recorder();
        var g = new TouchGestures(r);
        g.Down(1, 50, 400, 0);
        g.Move(1, 50, 300, 16);
        g.Move(1, 50, 200, 32);
        g.Up(1, 50, 200, 40);
        r.CanScroll = false;
        g.Advance(56);
        Assert.False(g.IsFlinging);

        var rest = new TouchGestures(new Recorder());
        rest.Down(1, 50, 400, 0);
        rest.Move(1, 50, 300, 16);
        rest.Up(1, 50, 300, 400);
        Assert.False(rest.IsFlinging);
    }

    [Fact]
    public void AFingerLandingDuringAFlingOnlyStopsIt()
    {
        var r = new Recorder();
        var g = new TouchGestures(r);
        g.Down(1, 50, 400, 0);
        g.Move(1, 50, 300, 16);
        g.Move(1, 50, 200, 32);
        g.Up(1, 50, 200, 40);
        Assert.True(g.IsFlinging);
        r.Log.Clear();
        g.Down(2, 50, 200, 50);
        g.Up(2, 50, 200, 60);
        Assert.False(g.IsFlinging);
        Assert.Empty(r.Log);
    }

    [Fact]
    public void ASecondFingerCancelsThePress()
    {
        var r = new Recorder();
        var g = new TouchGestures(r);
        g.Down(1, 50, 50, 0);
        g.Down(2, 90, 90, 5);
        g.Up(2, 90, 90, 10);
        g.Up(1, 50, 50, 20);
        Assert.Equal(["Down", "Cancel", "Leave"], r.Log);
    }

    // ---- through a real page ----

    private static AppHost Headless(string html, Action<OneRender.Interaction.InteractivePage>? setup = null) =>
        AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, Setup = setup });

    private const string Page =
        "<style>body{margin:0}#box{width:200px;height:100px;overflow:auto}#inner{height:1000px}#b{display:block;width:80px;height:40px}</style>" +
        "<button id=b>Go</button><div id=box><div id=inner>x</div></div><input id=f>";

    [Fact]
    public void ATapOnAButtonClicksItWithATouchPointer()
    {
        var types = new List<string>();
        var clicks = 0;
        using var host = Headless(Page, page =>
        {
            var b = EventTarget.Of(page.FindElement("b"));
            page.Events.AddEventListener(b, "pointerdown", e => types.Add(((PointerEvent)e).PointerType));
            page.Events.AddEventListener(b, "click", _ => clicks++);
        });
        host.Step(0);
        var b = host.BoundsOf("b")!.Value;
        host.Platform.Injector.Tap(host.Window.Id, b.X + 10, b.Y + 10);
        host.Step(0);
        Assert.Equal(1, clicks);
        Assert.Equal(["touch"], types);
    }

    [Fact]
    public void DraggingAScrollableBoxScrollsItAndFlingsOn()
    {
        using var host = Headless(Page);
        var t = 1000.0;
        host.TimeSource = () => t;
        host.Step(0);
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        var box = host.BoundsOf("box")!.Value;
        var x = box.X + 50;
        var y = box.Y + 90;
        inj.TouchDown(id, 1, x, y);
        host.Step(0);
        for (var i = 1; i <= 6; i++)
        {
            t += 10;
            inj.TouchMove(id, 1, x, y - (i * 12));
            host.Step(0);
        }

        var dragged = host.Page!.Layout.ScrollTop(host.Page.FindElement("box"));
        Assert.True(dragged > 40, $"dragged {dragged}");
        inj.TouchUp(id, 1, x, y - 72);
        host.Step(0);
        for (var i = 0; i < 30; i++)
        {
            t += 16;
            host.Step(0);
        }

        var flung = host.Page.Layout.ScrollTop(host.Page.FindElement("box"));
        Assert.True(flung > dragged + 20, $"flung {flung} from {dragged}");
    }

    // A page that has been still for IdleTrim gives its working memory back. A scroll after that must still change the picture, not only the layout.
    private const string TallRows =
        "<style>body{margin:0}.row{height:50px;border-bottom:1px solid #888;background:#eef}.row:nth-child(2n){background:#fee}</style>" +
        "<div class=row>1</div><div class=row>2</div><div class=row>3</div><div class=row>4</div><div class=row>5</div><div class=row>6</div>" +
        "<div class=row>7</div><div class=row>8</div><div class=row>9</div><div class=row>10</div><div class=row>11</div><div class=row>12</div>";

    [Fact]
    public void ADragAfterThePageWasStillDrawsWhereThePageIs()
    {
        using var host = AppHost.Create(new AppOptions(TallRows) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, IdleTrim = TimeSpan.FromMilliseconds(200) });
        host.Step(0);
        var root = host.Page!.Page.Document.Root.QuerySelector("html");
        var top = host.CaptureRasterized();
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        void Drag(float dy)
        {
            Thread.Sleep(400);
            host.Step(0);
            inj.TouchDown(id, 1, 100, 150);
            host.Step(0);
            for (var i = 1; i <= 12; i++)
            {
                Thread.Sleep(16);
                inj.TouchMove(id, 1, 100, 150 + (dy * i / 12));
                host.Step(0);
            }

            inj.TouchUp(id, 1, 100, 150 + dy);
            for (var i = 0; i < 40; i++)
            {
                Thread.Sleep(16);
                host.Step(0);
            }
        }

        Drag(-140);
        Assert.True(host.Page.Layout.ScrollTop(root) > 100);
        Assert.True(CapturedFrame.Compare(top, host.CaptureRasterized()).Max > 0, "the page scrolled but the picture did not change");
        Drag(1000);
        Assert.Equal(0, host.Page.Layout.ScrollTop(root));
        Assert.True(CapturedFrame.Compare(top, host.CaptureRasterized()).Max == 0, "the page is back at the top but the picture is not");
    }

    [Fact]
    public void BackClosesTheOpenDialogThenLeaves()
    {
        const string html = "<div id=d role=dialog aria-modal=true tabindex=0>Hi</div>";
        var closed = 0;
        using var host = Headless(html, page =>
        {
            var d = EventTarget.Of(page.FindElement("d"));
            page.Events.AddEventListener(d, "keydown", e =>
            {
                if (((KeyboardEvent)e).Key == "Escape")
                {
                    closed++;
                }
            });
            page.Focus(page.FindElement("d"));
        });
        host.Step(0);
        host.Platform.Injector.Back(host.Window.Id);
        host.Step(0);
        Assert.Equal(1, closed);
        Assert.False(host.IsClosed);
    }

    [Fact]
    public void BackWithNothingOpenClosesTheWindow()
    {
        using var host = Headless("<p id=p>hello</p>");
        host.Step(0);
        host.Platform.Injector.Back(host.Window.Id);
        host.Step(0);
        Assert.True(host.IsClosed);
    }

    [Fact]
    public void ABackHandlerThatHandlesItKeepsTheApp()
    {
        using var host = Headless("<p id=p>hello</p>");
        var calls = 0;
        host.MainWindow.BackHandler = () => { calls++; return true; };
        host.Step(0);
        host.Platform.Injector.Back(host.Window.Id);
        host.Step(0);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("<input id=f type=email>", KeyboardType.Email, ReturnKey.Default)]
    [InlineData("<input id=f type=number enterkeyhint=done>", KeyboardType.Number, ReturnKey.Done)]
    [InlineData("<input id=f inputmode=tel>", KeyboardType.Phone, ReturnKey.Default)]
    [InlineData("<input id=f type=text inputmode=decimal enterkeyhint=next>", KeyboardType.Number, ReturnKey.Next)]
    [InlineData("<input id=f type=password>", KeyboardType.Password, ReturnKey.Default)]
    [InlineData("<input id=f type=url enterkeyhint=go>", KeyboardType.Url, ReturnKey.Go)]
    [InlineData("<input id=f type=search>", KeyboardType.Text, ReturnKey.Search)]
    [InlineData("<textarea id=f></textarea>", KeyboardType.Text, ReturnKey.NewLine)]
    [InlineData("<input id=f inputmode=bogus>", KeyboardType.Text, ReturnKey.Default)]
    public void TheKeyboardFollowsTheFieldsMarkup(string html, KeyboardType keyboard, ReturnKey enter)
    {
        using var host = Headless(html, page => page.Focus(page.FindElement("f")));
        host.Step(0);
        var o = host.MainWindow.Screen.TextInputOptions();
        Assert.Equal(keyboard, o.Keyboard);
        Assert.Equal(enter, o.ReturnKey);
    }

    [Fact]
    public void AKeyboardTheSystemHidesTakesFocusOffTheFieldSoItDoesNotAskForTheKeyboardAgain()
    {
        using var host = Headless("<input id=f><button id=b>Go</button>", page => page.Focus(page.FindElement("f")));
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        host.Step(0);
        Assert.NotNull(host.MainWindow.Screen.TextCaretArea());
        inj.KeyboardChanged(id, 200);
        host.Step(0);
        Assert.NotNull(host.MainWindow.Screen.TextCaretArea());
        // The user pressed Back: the system hides the keyboard on its own.
        inj.KeyboardChanged(id, 0);
        host.Step(0);
        Assert.Null(host.MainWindow.Screen.TextCaretArea());
    }

    [Fact]
    public void AKeyboardTheSystemHidesInsideADialogLeavesFocusOnTheDialogSoBackStillClosesIt()
    {
        var closed = 0;
        using var host = Headless("<div id=d role=dialog aria-modal=true tabindex=-1><input id=f></div>", page =>
        {
            page.Events.AddEventListener(EventTarget.Of(page.FindElement("d")), "keydown", _ => closed++);
            page.Focus(page.FindElement("f"));
        });
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        host.Step(0);
        inj.KeyboardChanged(id, 200);
        host.Step(0);
        inj.KeyboardChanged(id, 0);
        host.Step(0);
        Assert.Null(host.MainWindow.Screen.TextCaretArea());
        Assert.True(host.MainWindow.Screen.Back());
        Assert.True(closed > 0, "Escape reached the dialog's key handler");
    }

    [Fact]
    public void AFieldKeepsFocusWhenTheKeyboardWasNeverUp()
    {
        using var host = Headless("<input id=f>", page => page.Focus(page.FindElement("f")));
        var inj = host.Platform.Injector;
        host.Step(0);
        inj.KeyboardChanged(host.Window.Id, 0);
        host.Step(0);
        Assert.NotNull(host.MainWindow.Screen.TextCaretArea());
    }

    [Fact]
    public void ATapOnAButtonWhileTheKeyboardIsUpHitsItEvenThoughTheTapHidesTheKeyboard()
    {
        const string html = "<div style='height:100vh;display:flex;flex-direction:column;justify-content:flex-end'><input id=i><button id=b>Cancel</button></div>";
        var clicks = 0;
        using var host = Headless(html, page =>
        {
            page.Events.AddEventListener(EventTarget.Of(page.FindElement("b")), "click", _ => clicks++);
            page.Focus(page.FindElement("i"));
        });
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        host.Step(0);
        inj.KeyboardChanged(id, 200);
        host.Step(0);
        var b = host.BoundsOf("b")!.Value;
        var (x, y) = (b.X + 10, b.Y + 10);
        inj.TouchDown(id, 1, x, y);
        host.Step(0);
        // The tap blurred the field, so the system hides the keyboard before the finger lifts.
        inj.KeyboardChanged(id, 0);
        host.Step(0);
        inj.TouchUp(id, 1, x, y);
        host.Step(0);
        Assert.Equal(1, clicks);
        Assert.True(host.BoundsOf("b")!.Value.Y > b.Y + 100, "the page lays out again once the finger is up");
    }

    // HTML: activating a label activates the control it labels, which for a text field means focus. A finger does it as a mouse does.
    [Theory]
    [InlineData("<label id=l for=f>Branch</label><input id=f>", true)]
    [InlineData("<label id=l for=f>Branch</label><input id=f>", false)]
    [InlineData("<label id=l>Branch <input id=f></label>", false)]
    [InlineData("<div style='display:flex;flex-direction:column;gap:8px'><label id=l for=f style='font-size:14px'>Branch</label><input id=f style='height:36px'></div>", false)]
    public void ActivatingALabelFocusesItsField(string html, bool mouse)
    {
        using var host = Headless("<body style='margin:0'>" + html);
        host.Step(0);
        var b = host.BoundsOf("l")!.Value;
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        if (mouse)
        {
            inj.PointerMove(id, b.X + 5, b.Y + 5);
            host.Step(0);
            inj.PointerButton(id, MouseButton.Left, true);
            inj.PointerButton(id, MouseButton.Left, false);
        }
        else
        {
            inj.Tap(id, b.X + 5, b.Y + 5);
        }

        host.Step(0);
        var page = host.Page!;
        Assert.False(page.FocusedElement.IsNull, "nothing has focus");
        Assert.Equal("f", page.GetAttribute(page.FocusedElement, "id"));
    }

    // A label click reaches a checkbox once (one toggle, one click on the control), and focuses it; a disabled control gets neither.
    [Theory]
    [InlineData("<label id=l for=c>Agree</label><input id=c type=checkbox>", false, true)]
    [InlineData("<label id=l>Agree <input id=c type=checkbox></label>", false, true)]
    [InlineData("<label id=l for=c>Agree</label><input id=c type=checkbox disabled>", true, false)]
    public void ActivatingALabelTogglesItsCheckboxOnceAndSkipsADisabledOne(string html, bool disabled, bool toggles)
    {
        var clicks = 0;
        using var host = Headless("<body style='margin:0'>" + html, page =>
            page.Events.AddEventListener(EventTarget.Of(page.FindElement("c")), "click", _ => clicks++));
        host.Step(0);
        var b = host.BoundsOf("l")!.Value;
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, b.X + 5, b.Y + 5);
        host.Step(0);
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
        var page = host.Page!;
        Assert.Equal(toggles, page.IsChecked(page.FindElement("c")));
        Assert.Equal(toggles ? 1 : 0, clicks);
        Assert.Equal(toggles, !page.FocusedElement.IsNull && page.GetAttribute(page.FocusedElement, "id") == "c");
        Assert.Equal(disabled, !toggles);
    }

    [Theory]
    [InlineData("<body style='margin:0;background:#101010'><div>x</div></body>", false)]
    [InlineData("<body style='margin:0;background:#ffffff'><div>x</div></body>", true)]
    [InlineData("<body style='margin:0'><div style='background:rgb(20 20 30)'>x</div></body>", false)]
    [InlineData("<body style='margin:0;background:#fafafa'><div style='background:rgba(0,0,0,0.1);height:50px'>x</div></body>", true)]
    [InlineData("<body style='margin:0;background:#0a0a0a'><div style='color:white;background:transparent'>x</div></body>", false)]
    [InlineData("<body style='margin:0;background:#1d4ed8'><div>x</div></body>", false)]
    [InlineData("<body style='margin:0;background:#fde047'><div>x</div></body>", true)]
    [InlineData("<body style='margin:0'><div>x</div></body>", true)]
    public void TheStatusBarIconsFollowTheColourAtTheTopEdgeOfThePage(string html, bool light)
    {
        using var host = Headless(html);
        host.Step(0);
        Assert.Equal(light, host.MainWindow.Screen.TopEdgeIsLight());
    }
}
