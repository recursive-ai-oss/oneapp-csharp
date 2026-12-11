#if ONEAPP_HARNESS
using OnePlatform;
using Xunit;

namespace OneApp.Tests;

/// <summary>Find in page, driven the way a person drives it: Ctrl+F, typing, Enter, Escape, and the bar's own verb.</summary>
[Collection("Harness listeners")]
public sealed class FindTests : IDisposable
{
    private const string Html = """
        <body style="margin:0;font:16px/24px sans-serif">
        <p id="a" style="margin:0;padding:8px">The quick brown fox jumps over the lazy dog. The end.</p>
        <p id="b" style="margin:0;padding:8px">Another paragraph, and then the second one.</p>
        <input id="f" value="in the field" style="margin:8px;width:300px">
        <div style="height:1200px"></div>
        <p id="far" style="margin:0;padding:8px">Down here is the last the.</p>
        </body>
        """;

    private readonly HarnessTests _h = new();

    public void Dispose() => _h.Dispose();

    private static string Ctrl => OperatingSystem.IsMacOS() ? "Meta" : "Ctrl";

    private AppHost Start(bool shortcut = true) =>
        AppHost.Create(new AppOptions(Html)
        {
            Title = "Find",
            Width = 640,
            Height = 360,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            FindShortcut = shortcut,
            Harness = "unix:" + _h.SocketPath("find"),
        });

    private static string Shot(string name)
    {
        var dir = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "find");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    [Fact]
    public void TheKeysOpenTheBarSearchStepAndCloseIt()
    {
        using var host = Start();
        var window = host.MainWindow;
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.False(window.IsFindOpen);
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+F\"}");
            Assert.True(window.IsFindOpen);
            await s.Call("capture", "{\"source\":\"raster\",\"path\":\"" + Shot("bar-empty.png").Replace("\\", "\\\\") + "\"}");

            // Typing goes to the bar, not to the field the page may have had focus in.
            await s.Call("type", "{\"text\":\"the\"}");
            Assert.Equal("the", window.FindQuery);
            // Three in the first paragraph, three in the second ("Another", "then", "the"), the field's value, and two in the far paragraph.
            Assert.Equal(9, window.FindCount);
            Assert.Equal(0, window.FindActiveIndex);
            await s.Call("capture", "{\"source\":\"raster\",\"path\":\"" + Shot("bar-the.png").Replace("\\", "\\\\") + "\"}");

            await s.Call("press", "{\"keys\":\"Enter\"}");
            Assert.Equal(1, window.FindActiveIndex);
            await s.Call("press", "{\"keys\":\"Shift+Enter\"}");
            await s.Call("press", "{\"keys\":\"Shift+Enter\"}");
            Assert.Equal(8, window.FindActiveIndex);
            // The last match is far down the page: it was scrolled to.
            var far = (await s.Call("query", "{\"selector\":\"#far\"}")).Json.GetProperty("matches")[0];
            Assert.True(far.GetProperty("visible").GetBoolean());
            await s.Call("capture", "{\"source\":\"raster\",\"path\":\"" + Shot("bar-last.png").Replace("\\", "\\\\") + "\"}");

            await s.Call("press", "{\"keys\":\"Backspace\"}");
            Assert.Equal("th", window.FindQuery);
            await s.Call("type", "{\"text\":\"zzz\"}");
            Assert.Equal(0, window.FindCount);
            await s.Call("capture", "{\"source\":\"raster\",\"path\":\"" + Shot("bar-none.png").Replace("\\", "\\\\") + "\"}");

            await s.Call("press", "{\"keys\":\"Escape\"}");
            Assert.False(window.IsFindOpen);
            Assert.Equal("", window.FindQuery);
            return 0;
        });
    }

    [Fact]
    public void TheVerbDrivesTheSameBarAndAnAppCanTurnTheKeyOff()
    {
        using var host = Start(shortcut: false);
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+F\"}");
            Assert.False((await s.Call("find")).Json.GetProperty("open").GetBoolean());

            var j = (await s.Call("find", "{\"query\":\"the\"}")).Json;
            Assert.True(j.GetProperty("open").GetBoolean());
            Assert.Equal(9, j.GetProperty("count").GetInt32());
            Assert.Equal(0, j.GetProperty("active").GetInt32());
            j = (await s.Call("find", "{\"step\":\"previous\"}")).Json;
            Assert.Equal(8, j.GetProperty("active").GetInt32());
            j = (await s.Call("find", "{\"close\":true}")).Json;
            Assert.False(j.GetProperty("open").GetBoolean());
            Assert.True((await s.Call("find", "{\"step\":\"next\"}")).IsError);
            return 0;
        });
    }

    [Fact]
    public void TheBarsButtonsAreClickable()
    {
        using var host = Start();
        var window = host.MainWindow;
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("find", "{\"query\":\"the\"}");
            // The buttons sit in the bar's right end: previous, next, close, 28 px each with 4 px between, 7 px from the right edge of a bar 16 px in from the window's.
            var right = 640 - 16 - 7;
            double At(int fromRight) => right - fromRight;
            await s.Call("click", "{\"x\":" + At(14 + (2 * 32)) + ",\"y\":32}");
            Assert.Equal(8, window.FindActiveIndex);
            await s.Call("click", "{\"x\":" + At(14 + 32) + ",\"y\":32}");
            Assert.Equal(0, window.FindActiveIndex);
            await s.Call("click", "{\"x\":" + At(14) + ",\"y\":32}");
            Assert.False(window.IsFindOpen);
            return 0;
        });
    }

    // The page and its painter belong to the thread that runs the loop; a script of the harness runs on another one, so what it asks of the page goes there.
    private static T OnUi<T>(AppHost host, Func<T> work)
    {
        if (host.IsOnUiThread)
        {
            return work();
        }

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Post(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task.GetAwaiter().GetResult();
    }

    private static OneApp.Accessibility.AtspiSnapshot Snapshot(AppHost host) => OnUi(host, () =>
    {
        var next = 0;
        var ids = new Dictionary<string, int>();
        return OneApp.Accessibility.AtspiSnapshot.Build(host, "find", key => ids.TryGetValue(key, out var id) ? id : ids[key] = ++next);
    });

    [Fact]
    public void TabWalksTheBarsFieldAndButtonsAndWrapsAndEnterPressesTheOneInFocus()
    {
        using var host = Start();
        var window = host.MainWindow;
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("find", "{\"query\":\"the\"}");
            string Focus() => Snapshot(host).Focused?.Name ?? "";
            Assert.Equal("Find in page", Focus());

            await s.Call("press", "{\"keys\":\"Tab\"}");
            Assert.Equal("Previous match", Focus());
            await s.Call("press", "{\"keys\":\"Tab\"}");
            Assert.Equal("Next match", Focus());
            await s.Call("press", "{\"keys\":\"Enter\"}");
            Assert.Equal(1, window.FindActiveIndex);
            await s.Call("press", "{\"keys\":\"Space\"}");
            Assert.Equal(2, window.FindActiveIndex);
            await s.Call("capture", "{\"source\":\"raster\",\"path\":\"" + Shot("bar-focus-next.png").Replace("\\", "\\\\") + "\"}");

            // Typing while a button has the keyboard does not edit the field.
            await s.Call("type", "{\"text\":\"xyz\"}");
            Assert.Equal("the", window.FindQuery);

            await s.Call("press", "{\"keys\":\"Tab\"}");
            Assert.Equal("Close find bar", Focus());
            await s.Call("press", "{\"keys\":\"Tab\"}");
            Assert.Equal("Find in page", Focus());
            await s.Call("press", "{\"keys\":\"Shift+Tab\"}");
            Assert.Equal("Close find bar", Focus());
            Assert.True(window.IsFindOpen);
            await s.Call("press", "{\"keys\":\"Enter\"}");
            Assert.False(window.IsFindOpen);
            return 0;
        });
    }

    [Fact]
    public void AnInputMethodsPreeditShowsInTheFieldAndOnlyItsCommittedTextIsSearched()
    {
        using var host = Start();
        var window = host.MainWindow;
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("find", "{\"query\":\"qu\"}");
            await s.Call("compose", "{\"preedit\":\"ick\"}");
            // Nothing is searched for until the text is committed.
            Assert.Equal("qu", window.FindQuery);
            await s.Call("capture", "{\"source\":\"raster\",\"path\":\"" + Shot("bar-preedit.png").Replace("\\", "\\\\") + "\"}");
            await s.Call("compose", "{\"commit\":true,\"text\":\"ick\"}");
            Assert.Equal("quick", window.FindQuery);
            Assert.Equal(1, window.FindCount);

            // A composition that is cancelled leaves the text as it was.
            await s.Call("compose", "{\"preedit\":\"zz\"}");
            host.Platform.Injector.Composition(window.Window.Id, "");
            Assert.Equal("quick", window.FindQuery);
            return 0;
        });
    }

    [Fact]
    public void KeysPressedWhileTheInputMethodHoldsAPreeditAreItsNotTheBars()
    {
        using var host = Start();
        var window = host.MainWindow;
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("find", "{\"query\":\"the\"}");
            var active = window.FindActiveIndex;
            await s.Call("compose", "{\"preedit\":\"zz\"}");

            // Enter that commits must not step to the next match, and Escape that cancels must not close the bar.
            await s.Call("press", "{\"keys\":\"Enter\"}");
            Assert.Equal(active, window.FindActiveIndex);
            await s.Call("press", "{\"keys\":\"Escape\"}");
            Assert.True(window.IsFindOpen);

            // With nothing composing, the same keys are the bar's again.
            host.Platform.Injector.Composition(window.Window.Id, "");
            await s.Call("press", "{\"keys\":\"Escape\"}");
            Assert.False(window.IsFindOpen);
            return 0;
        });
    }

    [Fact]
    public void TheBarIsInTheAccessibilityTreeWithItsCountAsAPoliteLiveRegionAndItsButtonsPress()
    {
        using var host = Start();
        var window = host.MainWindow;
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.DoesNotContain(Snapshot(host).ById.Values, n => n.AriaRole == "search");

            await s.Call("find", "{\"query\":\"the\"}");
            var before = Snapshot(host);
            var bar = before.ById.Values.Single(n => n.AriaRole == "search");
            Assert.Equal("Find in page", bar.Name);
            var field = before.ById.Values.Single(n => n.AriaRole == "searchbox");
            Assert.Equal("the", field.Text);
            Assert.Equal(OneApp.Accessibility.Atspi.Entry, field.Role);
            Assert.True(field.Has(OneApp.Accessibility.Atspi.Focused));
            var buttons = before.ById.Values.Where(n => n.AriaRole == "button" && n.Parent == bar).Select(n => n.Name).ToArray();
            Assert.Equal(["Previous match", "Next match", "Close find bar"], buttons);
            var status = before.ById.Values.Single(n => n.AriaRole == "status");
            Assert.Equal(1, status.Live);
            Assert.Equal("1 of 9", status.Spoken);
            // The bar sits in the window's top right.
            Assert.True(bar.Box.X + bar.Box.W > 600 && bar.Box.Y < 60);

            // A screen reader presses the next button: the page's match moves and the count is announced politely.
            var next = before.ById.Values.Single(n => n.Name == "Next match");
            Assert.True(OnUi(host, () => OneApp.Accessibility.PageActions.Press(next, static () => { })));
            Assert.Equal(1, window.FindActiveIndex);
            var after = Snapshot(host);
            var said = OneApp.Accessibility.AccessibilityDiff.Compare(before, after);
            Assert.Contains(said, c => c.Kind == OnePlatform.Accessibility.AccessibilityNotificationKind.Announcement && c.Text == "2 of 9" && !c.Assertive);

            // Setting the field's text searches.
            var sameField = after.ById.Values.Single(n => n.AriaRole == "searchbox");
            Assert.True(OnUi(host, () => OneApp.Accessibility.PageActions.ReplaceText(sameField, "fox", 3, static () => { })));
            Assert.Equal("fox", window.FindQuery);
            Assert.Equal(1, window.FindCount);

            var close = Snapshot(host).ById.Values.Single(n => n.Name == "Close find bar");
            Assert.True(OnUi(host, () => OneApp.Accessibility.PageActions.Press(close, static () => { })));
            Assert.False(window.IsFindOpen);
            Assert.DoesNotContain(Snapshot(host).ById.Values, n => n.AriaRole == "search");
            return 0;
        });
    }

    // The bar must not keep the loop awake: an app idles in the system's wait with the bar open, whichever control has the keyboard.
    [Fact]
    public void AnOpenBarLetsTheLoopSleep()
    {
        using var host = Start();
        host.Step(0);
        host.MainWindow.OpenFind("the");
        var inj = host.Platform.Injector;
        var id = host.MainWindow.Window.Id;
        for (var control = 0; control < 3; control++)
        {
            if (control > 0)
            {
                inj.KeyPress(id, Key.Tab);
            }

            host.Step(50);
            host.Step(50);
            var frames = host.PresentedFrames;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var turns = 0;
            while (clock.ElapsedMilliseconds < 800)
            {
                host.Step(800 - (int)clock.ElapsedMilliseconds);
                turns++;
            }

            Assert.Equal(frames, host.PresentedFrames);
            Assert.True(turns <= 3, $"the loop woke {turns} times in 0.8 s with the bar open (control {control})");
        }
    }
}
#endif
