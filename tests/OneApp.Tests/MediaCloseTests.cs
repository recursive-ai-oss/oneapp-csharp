using OnePlatform;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>
/// A window's page and players end when the window closes, also when a handler of that same page closes it, and code that still holds the page or
/// an element finds them quiet rather than failing.
/// </summary>
public sealed class MediaCloseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-media-close-" + Guid.NewGuid().ToString("N")[..8]);

    public MediaCloseTests()
    {
        Directory.CreateDirectory(_dir);
        var tone = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestMedia", "plain.mp3"));
        File.WriteAllBytes(Path.Combine(_dir, "tone.mp3"), [.. Enumerable.Repeat(tone, 60).SelectMany(b => b)]);
        File.WriteAllBytes(Path.Combine(_dir, "short.mp3"), tone);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Base => new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri;

    private AppHost Host() => AppHost.Create(new AppOptions("<p>main</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 200, BaseUrl = Base });

    private static void Until(AppHost host, Func<bool> done, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(20);
        while (!done() && DateTime.UtcNow < until)
        {
            host.Step(20);
        }

        if (!done())
        {
            Assert.Fail("timed out waiting for " + what + ": " + MediaPlaybackTests.Stall(host));
        }
    }

    // A second window with a sound loaded on the silent clock; the main window keeps the app running.
    private (AppWindow Window, HtmlMediaElement Media) Sound(AppHost host, string file = "tone.mp3", Action<AppWindow, HtmlMediaElement>? before = null)
    {
        var earlier = host.Media.Players.ToArray();
        var window = host.OpenWindow(new AppWindowOptions("<button id=b style='display:block;width:100px;height:40px'>close</button><audio id=m></audio>") { BaseUrl = Base });
        host.Step(0);
        var page = window.Page!;
        var element = page.MutableDocument!.GetElementById("m");
        var media = page.GetMedia(page.NodeOf(element))!;

        // The listeners are there before the file is named: the first events of a quickly opened file are not missed.
        before?.Invoke(window, media);
        element.SetAttribute("src", file);
        host.Step(0);
        host.Media.Players.Except(earlier).Single().SilentClockOnly = true;
        return (window, media);
    }

    // What an app's late code may still do with an element of a closed window.
    private static void UseAfterClose(AppHost host, AppWindow window, HtmlMediaElement media)
    {
        var seen = new System.Text.StringBuilder();
        void Note(string step)
        {
            host.Step(20);
            seen.Append(step).Append('=').Append(host.Media.Players.Count).Append(' ');
        }

        Note("closed");
        media.Play();
        Note("play");
        media.CurrentTime = 0.2;
        Note("seek");
        media.PlaybackRate = 2;
        media.Volume = 0.5;
        media.Muted = true;
        media.Pause();
        media.Play();
        Note("more");
        media.Load();
        Note("load");
        media.SetFullscreen(true);
        Note("fullscreen");
        _ = window.Page?.FindElement("b");
        _ = window.Page?.Page.Document;
        for (var i = 0; i < 20; i++)
        {
            host.Step(20);
        }

        Assert.True(host.Media.Players.Count == 0, "players: " + seen);
    }

    [Theory]
    [InlineData("loadedmetadata")]
    [InlineData("canplay")]
    [InlineData("play")]
    [InlineData("playing")]
    [InlineData("timeupdate")]
    [InlineData("seeked")]
    [InlineData("volumechange")]
    [InlineData("pause")]
    [InlineData("ended")]
    public void AMediaEventHandlerClosesItsOwnWindow(string type)
    {
        using var host = Host();
        var closed = false;
        var (window, media) = Sound(host, type == "ended" ? "short.mp3" : "tone.mp3", (w, _) =>
        {
            w.Page!.Events.AddEventListener(EventTarget.Of(w.Page.FindElement("m")), type, _ =>
            {
                if (!closed)
                {
                    closed = true;
                    w.Close();
                }
            });
        });

        if (!closed)
        {
            Until(host, () => closed || media.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        }

        if (!closed)
        {
            media.Volume = 0.7;
            media.Play();
            if (type is "seeked")
            {
                media.CurrentTime = 0.3;
            }

            if (type is "pause")
            {
                Until(host, () => media.CurrentTime > 0.05, "playback");
                media.Pause();
            }
        }

        Until(host, () => closed, type);
        Assert.True(window.IsClosed);
        UseAfterClose(host, window, media);
    }

    [Theory]
    [InlineData("click")]
    [InlineData("keydown")]
    public void AnInputHandlerClosesItsOwnWindow(string type)
    {
        using var host = Host();
        var (window, media) = Sound(host);
        Until(host, () => media.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        media.Play();
        window.Page!.Events.AddEventListener(EventTarget.Of(window.Page.FindElement("b")), type, _ => window.Close());
        var inj = host.Platform.Injector;
        var id = window.Window.Id;
        inj.PointerMove(id, 50, 20);
        if (type == "keydown")
        {
            window.Page.Focus(window.Page.FindElement("b"), cancellationToken: TestContext.Current.CancellationToken);
            inj.Key(id, Key.A, true);
        }
        else
        {
            inj.PointerButton(id, MouseButton.Left, true);
            inj.PointerButton(id, MouseButton.Left, false);
        }

        host.Step(0);
        host.Step(20);
        Assert.True(window.IsClosed);
        UseAfterClose(host, window, media);
    }

    [Fact]
    public void AClosedHandlerStillReadsWhereThePlayerStood()
    {
        using var host = Host();
        var (window, media) = Sound(host);
        Until(host, () => media.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        media.Play();
        Until(host, () => media.CurrentTime > 0.1, "playback");
        double? at = null;
        var alive = 0;
        window.Closed += () =>
        {
            at = media.CurrentTime;
            alive = host.Media.Players.Count;
        };
        window.Close();
        Assert.True(at > 0.1);
        Assert.Equal(1, alive);
        Assert.Empty(host.Media.Players);
    }

    [Fact]
    public void AHiddenWindowKeepsPlaying()
    {
        using var host = Host();
        var (window, media) = Sound(host);
        Until(host, () => media.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        media.Play();
        Assert.SkipUnless(window.CanHide, "this window system cannot hide a window");
        window.Hide();
        var at = media.CurrentTime;
        Until(host, () => media.CurrentTime > at + 0.2, "playback while hidden");
        Assert.Single(host.Media.Players);
    }

    [Fact]
    public void DisposingTheAppEndsThePlayersOfEveryWindow()
    {
        var host = Host();
        var players = new List<OneApp.Media.AudioPlayer>();
        using (host)
        {
            for (var i = 0; i < 3; i++)
            {
                var (_, media) = Sound(host);
                Until(host, () => media.ReadyState >= MediaReadyState.EnoughData, "the file to load");
                media.Play();
                Until(host, () => media.CurrentTime > 0.05, "playback");
            }

            players.AddRange(host.Media.Players);
            Assert.Equal(3, players.Count);
        }

        Assert.Empty(host.Media.Players);
        Assert.All(players, p => Assert.False(p.HoldsDevice));
    }

    [Fact]
    public void ATimeUpdateAtTheEndThatClosesTheWindowEndsTheTickThere()
    {
        using var host = Host();
        var (window, media) = Sound(host, "short.mp3");
        Until(host, () => media.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        window.Page!.Events.AddEventListener(EventTarget.Of(window.Page.FindElement("m")), "timeupdate", _ =>
        {
            if (!window.IsClosed && media.CurrentTime >= media.Duration - 0.01)
            {
                window.Close();
            }
        });
        media.Play();
        Until(host, () => window.IsClosed, "the last position report");
        for (var i = 0; i < 10; i++)
        {
            host.Step(20);
        }

        // The player is gone: the tick that reported the position says nothing more about it.
        Assert.False(media.Ended);
    }

    [Fact]
    public void ASeekOnAClosedPlayerDoesNotWaitForItsReader()
    {
        using var host = Host();
        var (window, media) = Sound(host);
        Until(host, () => media.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        var player = host.Media.Players.Single();

        // A decoder that never answers holds the reader's lock for good.
        var reader = typeof(OneApp.Media.AudioPlayer).GetField("_reader", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(player)!;
        using var taken = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        var stuck = new Thread(() =>
        {
            lock (reader)
            {
                taken.Set();
                done.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
            }
        });
        stuck.Start();
        Assert.True(taken.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        window.Close();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        media.CurrentTime = 0.2;
        media.PlaybackRate = 2;
        player.Seek(0.3);
        var took = clock.Elapsed;
        done.Set();
        stuck.Join();
        Assert.True(took < TimeSpan.FromSeconds(10), $"seeking took {took.TotalSeconds:F1} s");
    }

    [Fact]
    public void AComponentHandlerClosesItsOwnWindow()
    {
        using var host = Host();
        var stage = new CloserStage();
        var window = host.OpenWindow(new AppWindowOptions(stage) { BaseUrl = Base });
        host.Step(0);
        stage.Closer = window.Close;
        var b = window.Page!.FindElement("close");
        window.Page.Focus(b, cancellationToken: TestContext.Current.CancellationToken);
        var inj = host.Platform.Injector;
        inj.Key(window.Window.Id, Key.Enter, true);
        host.Step(0);
        host.Step(20);
        Assert.True(window.IsClosed);
        Assert.True(stage.Closed);

        // Work that was still under way: it changes the component and asks its elements for things.
        stage.Later();
        for (var i = 0; i < 5; i++)
        {
            host.Step(20);
        }
    }

    [Fact]
    public void AScreenReadersPictureFollowsAWindowThatCloses()
    {
        using var host = Host();
        var (window, _) = Sound(host);
        var ids = new Dictionary<string, int>();
        var live = new OneApp.Accessibility.AtspiLive(host, "t", k => ids.TryGetValue(k, out var id) ? id : ids[k] = ids.Count + 1);
        var frames = live.Refresh().Root.Children.Count;
        window.Close();
        host.Step(20);
        Assert.Equal(frames - 1, live.Refresh().Root.Children.Count);
    }

    [Fact]
    public void AClosedHandlerClosesAnotherWindow()
    {
        using var host = Host();
        var (first, _) = Sound(host);
        var (second, _) = Sound(host);
        second.Closed += first.Close;
        second.Close();
        host.Step(20);
        Assert.True(first.IsClosed);
        Assert.Empty(host.Media.Players);
    }

    [Fact]
    public void AComponentUsesItsVideoAfterItsWindowClosed()
    {
        using var host = Host();
        var stage = new MediaStage { Src = "tone.mp3" };
        var window = host.OpenWindow(new AppWindowOptions(stage) { BaseUrl = Base });
        host.Step(0);
        host.Media.Players.Single().SilentClockOnly = true;
        Until(host, () => stage.Log.Contains("metadata;", StringComparison.Ordinal), "the file to load");
        stage.Clip.Media.Play();
        host.Step(20);
        window.Close();
        Assert.True(host.Media.Players.Count == 0, "at the close");

        stage.Clip.Media.Play();
        stage.Clip.Media.CurrentTime = 0.2;
        stage.Clip.Media.PlaybackRate = 2;
        stage.Clip.Media.Pause();
        _ = stage.Clip.Media.State;
        host.Step(20);
        Assert.True(host.Media.Players.Count == 0, "after the commands");
        stage.Src = "short.mp3";
        for (var i = 0; i < 20; i++)
        {
            host.Step(20);
        }

        Assert.Empty(host.Media.Players);
    }
}
