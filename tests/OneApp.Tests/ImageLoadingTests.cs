using System.Net;
using System.Runtime.CompilerServices;
using OnePlatform;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>
/// Pictures a page names by address: relative to the app's base address, against a <c>&lt;base href&gt;</c>, from a <c>file:</c> address, from a server in
/// the background, from a style sheet in a folder of its own; <c>load</c> and <c>error</c> events; <c>srcset</c> and <c>picture</c>.
/// </summary>
public sealed class ImageLoadingTests : IDisposable
{
    private static readonly string[] Ids = ["a", "b"];
    private static readonly string[] Types = ["load", "error"];
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-img-" + Guid.NewGuid().ToString("N")[..8]);

    public ImageLoadingTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "img"));
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        Directory.CreateDirectory(Path.Combine(_dir, "css"));
        File.WriteAllBytes(Path.Combine(_dir, "img", "red.png"), Png(20, 10, 255, 0, 0));
        File.WriteAllBytes(Path.Combine(_dir, "red.png"), Png(20, 10, 255, 0, 0));
        File.WriteAllBytes(Path.Combine(_dir, "img", "blue.png"), Png(40, 20, 0, 0, 255));
        File.WriteAllBytes(Path.Combine(_dir, "img", "green.png"), Png(40, 20, 0, 255, 0));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static byte[] Png(int width, int height, byte r, byte g, byte b)
    {
        var px = new byte[width * height * 4];
        for (var i = 0; i < px.Length; i += 4)
        {
            (px[i], px[i + 1], px[i + 2], px[i + 3]) = (r, g, b, 255);
        }

        return new CapturedFrame(width, height, px, "test").ToPng();
    }

    private string Root(string sub = "") => new Uri(Path.Combine(_dir, sub) + Path.DirectorySeparatorChar).AbsoluteUri;

    private static AppHost Open(string html, string? baseUrl, Action<InteractivePage>? setup = null) =>
        AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 200, Height = 100, BaseUrl = baseUrl, Setup = setup });

    private static (byte R, byte G, byte B) At(CapturedFrame f, int x, int y)
    {
        var i = ((y * f.Width) + x) * 4;
        return (f.Rgba[i], f.Rgba[i + 1], f.Rgba[i + 2]);
    }

    private static CapturedFrame Frame(AppHost host)
    {
        host.Step(0);
        return host.CaptureRasterized();
    }

    private static string Page(string body, string head = "") => $"<html><head>{head}</head><body style='margin:0;background:#fff'>{body}</body></html>";

    private static string Red(string src) => $"<img src='{src}' width=20 height=10>";

    [Fact]
    public void ARelativeAddressIsLoadedFromTheBaseFolder()
    {
        using var host = Open(Page(Red("img/red.png")), Root());
        Assert.Equal((255, 0, 0), At(Frame(host), 5, 5));
    }

    // The headless window has no display to move between, so this is the call a real backend makes when the window's scale changes.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ApplyScale")]
    private static extern void ApplyScale(Window window, float scale);

    [Fact]
    public void AScaleChangeChoosesAnotherPicture()
    {
        using var host = Open(Page("<img id=a src='img/red.png' srcset='img/red.png 1x, img/blue.png 2x'>"), Root());
        Assert.Equal((255, 0, 0), At(Frame(host), 5, 5));
        foreach (var (scale, colour) in new[] { (2f, (0, 0, 255)), (1f, (255, 0, 0)) })
        {
            ApplyScale(host.MainWindow.Window, scale);
            host.Step(0);
            host.Step(0);
            Assert.Equal(scale, host.MainWindow.Scale);
            var (r, g, b) = At(Frame(host), 5, 5);
            Assert.Equal(colour, ((int)r, (int)g, (int)b));
        }
    }

    [Fact]
    public void AResizeChoosesAnotherPicture()
    {
        using var host = Open(Page("<picture><source media='(max-width: 150px)' srcset='img/blue.png'><img id=a src='img/red.png'></picture>"), Root());
        Assert.Equal((255, 0, 0), At(Frame(host), 5, 5));
        host.MainWindow.Resize(100, 100);
        host.Step(0);
        host.Step(0);
        Assert.Equal((0, 0, 255), At(Frame(host), 5, 5));
        Assert.Equal(40, host.BoundsOf("a")!.Value.W);
    }

    [Fact]
    public void ADotDotAddressClimbsOutOfTheBaseFolder()
    {
        using var host = Open(Page(Red("../img/red.png")), Root("sub"));
        Assert.Equal((255, 0, 0), At(Frame(host), 5, 5));
    }

    [Fact]
    public void ABaseElementMovesWhereRelativeAddressesStart()
    {
        using var host = Open(Page(Red("red.png"), "<base href='img/'>"), Root());
        Assert.Equal((255, 0, 0), At(Frame(host), 5, 5));
    }

    [Fact]
    public void AFileAddressIsLoadedWhateverTheBase()
    {
        var url = new Uri(Path.Combine(_dir, "img", "red.png")).AbsoluteUri;
        using var host = Open(Page(Red(url)), "https://example.invalid/app/");
        Assert.Equal((255, 0, 0), At(Frame(host), 5, 5));
    }

    [Fact]
    public void ABackgroundUrlInALinkedSheetIsRelativeToTheSheet()
    {
        File.WriteAllText(Path.Combine(_dir, "css", "s.css"), "#box { width: 20px; height: 10px; background: url(../img/red.png); }");
        using var host = Open(Page("<div id=box></div>", "<link rel=stylesheet href='css/s.css'>"), Root());
        Assert.Equal((255, 0, 0), At(Frame(host), 5, 5));
    }

    [Fact]
    public void ABackgroundUrlInAnInlineStyleIsRelativeToTheBase()
    {
        using var host = Open(Page("<div id=box></div>", "<style>#box { width: 20px; height: 10px; background: url(img/red.png); }</style>"), Root());
        Assert.Equal((255, 0, 0), At(Frame(host), 5, 5));
    }

    [Fact]
    public void LoadFiresForAPictureThatIsThereAndErrorForOneThatIsNot()
    {
        var log = new List<string>();
        using var host = Open(Page("<img id=a src='img/red.png'><img id=b src='img/nope.png' width=20 height=10>"), Root(), page =>
        {
            foreach (var id in Ids)
            {
                foreach (var type in Types)
                {
                    page.Events.AddEventListener(EventTarget.Of(page.FindElement(id)), type, _ => log.Add(id + ":" + type));
                }
            }
        });
        host.Step(0);
        host.Step(0);
        Assert.Equal(["a:load", "b:error"], log);
    }

    [Fact]
    public void AMissingPictureStillLaysOutWithItsBoxAndIsNotDrawn()
    {
        using var host = Open(Page("<img id=b src='img/nope.png' alt='' width=20 height=10>"), Root());
        var frame = Frame(host);
        Assert.NotNull(host.BoundsOf("b"));
        Assert.Equal((255, 255, 255), At(frame, 15, 8));
    }

    [Fact]
    public void ComponentsGetLoadAndErrorOnTheImage()
    {
        var stage = new ImageStage { Src = "img/red.png" };
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, BaseUrl = Root() });
        host.Step(0);
        host.Step(0);
        Assert.Equal("1/0", host.TextOf("report"));
        stage.Src = "img/nope.png";
        host.Step(0);
        host.Step(0);
        Assert.Equal("1/1", host.TextOf("report"));
    }

    [Fact]
    public void ASmallerFileThatArrivesLaterLaysThePageOutAgain()
    {
        var gate = new TaskCompletionSource();
        var (server, url) = Serve(async () => { await gate.Task; return Png(40, 20, 0, 0, 255); });
        try
        {
            var log = new List<string>();
            using var host = Open(Page("<img id=a src='" + url + "'><p id=below style='margin:0'>x</p>"), Root(), page =>
                page.Events.AddEventListener(EventTarget.Of(page.FindElement("a")), "load", _ => log.Add("load")));
            host.Step(0);
            var before = host.BoundsOf("below")!.Value;
            Assert.Empty(log);
            gate.SetResult();
            Wait(host, () => log.Count > 0);
            var after = host.BoundsOf("below")!.Value;
            Assert.True(after.Y > before.Y + 2, $"the paragraph moved from {before.Y} to {after.Y}");
            Assert.Equal(40, host.BoundsOf("a")!.Value.W);
            Assert.Equal((0, 0, 255), At(host.CaptureRasterized(), 5, 5));
        }
        finally
        {
            server.Stop();
        }
    }

    [Fact]
    public void APictureFetchedAfterAnotherLoadsToo()
    {
        var (server, url) = Serve(() => Task.FromResult<byte[]?>(Png(40, 20, 0, 0, 255)));
        try
        {
            var log = new List<string>();
            using var host = Open(Page("<img id=a src='" + url + "?1'><img id=b src='" + url + "?2'>"), Root(), page =>
            {
                foreach (var id in Ids)
                {
                    var element = EventTarget.Of(page.FindElement(id));
                    foreach (var type in Types)
                    {
                        page.Events.AddEventListener(element, type, _ => log.Add(id + ":" + type));
                    }
                }
            });
            Wait(host, () => log.Count > 1);
            Assert.Equal(["a:load", "b:load"], log.Order());
        }
        finally
        {
            server.Stop();
        }
    }

    [Fact]
    public void AServerThatAnswersNotFoundFiresError()
    {
        var (server, url) = Serve(() => Task.FromResult<byte[]?>(null));
        try
        {
            var log = new List<string>();
            using var host = Open(Page("<img id=a src='" + url + "' width=20 height=10>"), Root(), page =>
                page.Events.AddEventListener(EventTarget.Of(page.FindElement("a")), "error", _ => log.Add("error")));
            Wait(host, () => log.Count > 0);
            Assert.Equal(["error"], log);
        }
        finally
        {
            server.Stop();
        }
    }

    [Fact]
    public void SrcsetPicksTheDensityOfTheScreenAndPictureTheFirstMatchingSource()
    {
        var one = "<img id=a width=40 height=20 src='img/red.png' srcset='img/red.png 1x, img/blue.png 2x'>";
        using var host = Open(Page(one), Root());
        // A headless window is scale 1, so the 1x candidate shows.
        Assert.Equal((255, 0, 0), At(Frame(host), 5, 5));
        var pic = "<picture><source media='(min-width: 100px)' srcset='img/green.png'><img id=a width=40 height=20 src='img/red.png'></picture>";
        using var wide = Open(Page(pic), Root());
        Assert.Equal((0, 255, 0), At(Frame(wide), 5, 5));
        var narrow = "<picture><source media='(min-width: 900px)' srcset='img/green.png'><img id=a width=40 height=20 src='img/red.png'></picture>";
        using var small = Open(Page(narrow), Root());
        Assert.Equal((255, 0, 0), At(Frame(small), 5, 5));
    }

    [Fact]
    public void ADensityCandidateIsShownAtItsDensityCorrectedSize()
    {
        using var host = Open(Page("<img id=a srcset='img/blue.png 2x'>"), Root());
        host.Step(0);
        var b = host.BoundsOf("a")!.Value;
        Assert.Equal((20, 10), ((int)b.W, (int)b.H));
    }

    [Theory]
    [InlineData("a.png 1x, b.png 2x", 1, "a.png")]
    [InlineData("a.png 1x, b.png 2x", 2, "b.png")]
    [InlineData("a.png 1x, b.png 2x", 3, "b.png")]
    [InlineData("a-320.png 320w, b-640.png 640w", 1, "a-320.png")]
    public void SrcsetSelection(string srcset, double dpr, string expected)
    {
        var chosen = Rendering.ImageSelection.Choose(new Rendering.ImageCandidates(null, srcset, "320px", null), 800, 600, dpr);
        Assert.Equal(expected, chosen!.Value.Url);
    }

    [Fact]
    public void SizesAndWidthDescriptorsPickByDensity()
    {
        var sizes = "(min-width: 600px) 300px, 100vw";
        var wide = Rendering.ImageSelection.Choose(new Rendering.ImageCandidates(null, "s.png 300w, m.png 600w, l.png 1200w", sizes, null), 800, 600, 2);
        Assert.Equal("m.png", wide!.Value.Url);
        var narrow = Rendering.ImageSelection.Choose(new Rendering.ImageCandidates(null, "s.png 300w, m.png 600w, l.png 1200w", sizes, null), 300, 600, 1);
        Assert.Equal("s.png", narrow!.Value.Url);
    }

    private static void Wait(AppHost host, Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        while (!done() && DateTime.UtcNow < until)
        {
            host.Step(20);
        }

        Assert.True(done(), "the picture did not arrive in 15 s");
    }

    private static (HttpListener Server, string Url) Serve(Func<Task<byte[]?>> body)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var port = Random.Shared.Next(20000, 60000);
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            try
            {
                listener.Start();
            }
            catch (HttpListenerException)
            {
                continue;
            }

            _ = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    HttpListenerContext ctx;
                    try
                    {
                        ctx = await listener.GetContextAsync();
                    }
                    catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                    {
                        return;
                    }

                    _ = Task.Run(async () =>
                    {
                        var bytes = await body();
                        if (bytes is null)
                        {
                            ctx.Response.StatusCode = 404;
                        }
                        else
                        {
                            ctx.Response.ContentType = "image/png";
                            await ctx.Response.OutputStream.WriteAsync(bytes);
                        }

                        ctx.Response.Close();
                    });
                }
            });
            return (listener, $"http://127.0.0.1:{port}/pic.png");
        }

        throw new InvalidOperationException("no free port");
    }
}
