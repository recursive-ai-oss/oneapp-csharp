using OnePlatform;
using OneUI.Components;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Tests;

/// <summary>What a host that embeds another document layer needs: the page's document, the frame hook, Invalidate and the custom-element hook.</summary>
public sealed class EmbeddingTests
{
    private const string Html = "<body style='margin:0;font:20px sans-serif'><p id=msg style='margin:0;padding:10px;background:#fff'>before</p></body>";

    private static AppHost OpenHtml() =>
        AppHost.Create(new AppOptions(Html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 120 });

    private static MutableNode El(AppHost host, string id)
    {
        var page = host.MainWindow.Page!;
        return page.MutableNodeOf(page.FindElement(id));
    }

    private static void Save(CapturedFrame frame, string name)
    {
        if (Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame.SavePng(Path.Combine(dir, name));
        }
    }

    [Fact]
    public void AnHtmlPageIsMadeOverAMutableDocument()
    {
        using var host = OpenHtml();
        Assert.Null(host.MainWindow.Page);
        host.Step(0);
        var page = host.MainWindow.Page!;
        Assert.NotNull(page.MutableDocument);
        Assert.Same(page, host.Page);
        Assert.Equal("before", host.TextOf("msg"));
    }

    [Fact]
    public void AComponentPageIsMadeOverAMutableDocumentToo()
    {
        using var host = AppHost.Create(new AppOptions(new Counter()) { Backend = PlatformBackendKind.Headless, UseGpu = false });
        host.Step(0);
        Assert.NotNull(host.MainWindow.Page!.MutableDocument);
    }

    [Fact]
    public void AnEditToTheDocumentShowsAfterInvalidate()
    {
        using var host = OpenHtml();
        host.Step(0);
        var before = host.CaptureRasterized();
        Save(before, "invalidate-before.png");
        // Made by a timer on another thread, posted to the UI thread the way a host's own timers do.
        using var done = new ManualResetEventSlim();
        using var timer = new Timer(_ => host.Post(() =>
        {
            El(host, "msg").FirstChild.SetData("after");
            host.Invalidate();
            done.Set();
        }), null, 20, Timeout.Infinite);
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!done.IsSet && DateTime.UtcNow < until)
        {
            host.Step(20);
        }

        Assert.True(done.IsSet);
        host.Step(0);
        Assert.Equal("after", host.TextOf("msg"));
        var after = host.CaptureRasterized();
        Save(after, "invalidate-after.png");
        Assert.NotEqual(before.Rgba.ToArray(), after.Rgba.ToArray());
    }

    [Fact]
    public void AnEditWithoutInvalidateWaitsForTheNextFrame()
    {
        using var host = OpenHtml();
        host.Step(0);
        El(host, "msg").FirstChild.SetData("quiet");
        // Reading the page flushes it, so a host that reads sees its own edit; drawing waits for Invalidate.
        var page = host.MainWindow.Page!;
        Assert.Equal("quiet", page.GetTextContent(page.FindElement("msg")));
    }

    [Fact]
    public void TheFrameHookRunsOncePerDrawnFrameAndNeverWhenIdle()
    {
        using var host = OpenHtml();
        var frames = 0;
        host.MainWindow.BeforeFrame += () => frames++;
        host.Step(0);
        var first = frames;
        Assert.Equal(1, first);
        for (var i = 0; i < 20; i++)
        {
            host.Step(1);
        }

        Assert.Equal(first, frames);
        host.MainWindow.Invalidate();
        host.Step(0);
        host.Step(0);
        Assert.Equal(first + 1, frames);
    }

    [Fact]
    public void EditsMadeInTheFrameHookShowInThatFrameAndAnotherFrameIsAsked()
    {
        using var host = OpenHtml();
        var frames = 0;
        var window = host.MainWindow;
        window.BeforeFrame += () =>
        {
            frames++;
            El(host, "msg").FirstChild.SetData("frame " + frames);
            if (frames < 3)
            {
                window.Invalidate();
            }
        };
        for (var i = 0; i < 10; i++)
        {
            host.Step(0);
        }

        Assert.Equal(3, frames);
        Assert.Equal("frame 3", host.TextOf("msg"));
        var shot = host.CaptureRasterized();
        Save(shot, "frame-hook.png");
        var idle = frames;
        for (var i = 0; i < 10; i++)
        {
            host.Step(1);
        }

        Assert.Equal(idle, frames);
    }

    // A hand-written component with a custom element: a property, a listener for a type the page never raises, and an ordinary click listener.
    private sealed class TabStrip : Component
    {
        public int Raised;

        protected override void Build(Scope scope, int parent, int before)
        {
            var tabs = scope.Element("x-tabs");
            scope.Attr(tabs, "id", "tabs");
            Context.SetProperty(tabs, "selected", "2");
            scope.Listen<DomEvent>(tabs, "tab-change", e => Raised++);
            var inner = scope.Element("span");
            scope.Attr(inner, "id", "inner");
            scope.Insert(tabs, inner);
            var plain = scope.Element("div");
            scope.Listen<DomEvent>(plain, "tab-change", e => Raised += 100);
            scope.Insert(plain, tabs);
            scope.Insert(parent, plain, before);
        }
    }

    private sealed class Hook : IElementInterop
    {
        public IElementEvents Events = null!;
        public readonly List<string> Log = [];

        public void Attach(IElementEvents events) => Events = events;

        public void SetProperty(MutableNode element, string name, object? value) => Log.Add($"set {element.LocalName}.{name}={value}");

        public void AddListener(MutableNode element, string type) => Log.Add($"on {element.LocalName} {type}");

        public void RemoveListener(MutableNode element, string type) => Log.Add($"off {element.LocalName} {type}");
    }

    [Fact]
    public void ACustomElementsPropertiesAndListenersGoToTheHookAndItsEventsComeBack()
    {
        var hook = new Hook();
        var tabs = new TabStrip();
        using var host = AppHost.Create(new AppOptions(tabs) { Backend = PlatformBackendKind.Headless, UseGpu = false, ElementInterop = hook });
        host.Step(0);
        Assert.Contains("set x-tabs.selected=2", hook.Log);
        Assert.Contains("on x-tabs tab-change", hook.Log);
        Assert.DoesNotContain(hook.Log, l => l.StartsWith("on div", StringComparison.Ordinal));

        var doc = host.MainWindow.Page!.MutableDocument!;
        var element = El(host, "tabs");
        var target = hook.Events.TargetOf(element);
        Assert.True(target > 0);
        Assert.Equal(0, hook.Events.TargetOf(doc.DocumentElement));

        // It bubbles to the ancestor's handler too, in order, as a DOM event does.
        Assert.True(hook.Events.Raise(new DomEvent("tab-change") { Target = target }));
        Assert.Equal(101, tabs.Raised);
        hook.Events.Raise(new DomEvent("tab-change") { Target = target }, bubbles: false);
        Assert.Equal(102, tabs.Raised);
        // From the child element: its ancestors' handlers run.
        var inner = hook.Events.TargetOf(El(host, "inner"));
        hook.Events.Raise(new DomEvent("tab-change") { Target = inner });
        Assert.Equal(203, tabs.Raised);
    }

    [Fact]
    public void WithoutAHookAPropertyOtherThanValueOrCheckedIsStillRefused()
    {
        var tabs = new TabStrip();
        // The component sets "selected" on a custom element; with no hook that is the error it always was.
        Assert.ThrowsAny<Exception>(() =>
        {
            using var host = AppHost.Create(new AppOptions(tabs) { Backend = PlatformBackendKind.Headless, UseGpu = false });
            host.Step(0);
        });
    }
}
