using OnePlatform;
using RecursiveAI.OneHtml.Mutation;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A proxy that counts how many are alive: made by the hook, disposed by the host when its element goes.</summary>
[RecursiveAI.OneWebRuntime.Proxies.JsElement("x-row")]
public sealed class RowProxy : IDisposable
{
    public static int Live { get; set; }

    public RowProxy() => Live++;

    public int Volume { get; set; }

    public event Action? Ready;

    public void RaiseReady() => Ready?.Invoke();

    public void Dispose() => Live--;
}

/// <summary>Typed property values and typed element proxies reach a window's custom-element hook.</summary>
public sealed class ElementProxyTests
{
    /// <summary>A hook as a script runtime would write it: it records what it is told and builds each proxy around the element OneApp made.</summary>
    private sealed class Hook : IElementInterop
    {
        public IElementEvents Events = null!;
        public readonly List<(string Element, string Name, object? Value)> Sets = [];
        public readonly List<string> Listeners = [];
        public int ProxiesMade;

        public void Attach(IElementEvents events) => Events = events;

        public void SetProperty(MutableNode element, string name, object? value) => Sets.Add((element.LocalName, name, value));

        public void AddListener(MutableNode element, string type) => Listeners.Add(element.LocalName + " " + type);

        public void RemoveListener(MutableNode element, string type)
        {
        }

        public object GetProxy(MutableNode element, string tag)
        {
            ProxiesMade++;
            return tag == "x-player" ? new PlayerProxy(element) : throw new InvalidOperationException("no proxy for " + tag);
        }
    }

    private static AppHost Open(Stage stage, IElementInterop? hook) =>
        AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, ElementInterop = hook });

    [Fact]
    public void PropertiesArriveWithTheirTypes()
    {
        var hook = new Hook();
        var stage = new Stage { Source = "a.mp4", Volume = 3, Muted = true };
        using var host = Open(stage, hook);
        host.Step(0);

        Assert.Contains(("x-player", "src", (object?)"a.mp4"), hook.Sets);
        var volume = Assert.Single(hook.Sets, s => s.Name == "volume");
        Assert.IsType<double>(volume.Value);
        Assert.Equal(3.0, volume.Value);
        Assert.Contains(("x-player", "muted", (object?)true), hook.Sets);

        hook.Sets.Clear();
        stage.Volume = 7;
        stage.Muted = false;
        stage.Cap = 12;
        host.Step(0);
        Assert.Contains(("x-player", "volume", (object?)7.0), hook.Sets);
        Assert.Contains(("x-player", "muted", (object?)false), hook.Sets);
        Assert.Contains(("x-player", "cap", (object?)12.0), hook.Sets);
        stage.Cap = null;
        host.Step(0);
        Assert.Contains(("x-player", "cap", (object?)null), hook.Sets);
    }

    [Fact]
    public void RefResolvesToAProxyBuiltFromTheElementTheHostMade()
    {
        var hook = new Hook();
        var stage = new Stage();
        using var host = Open(stage, hook);
        host.Step(0);

        Assert.True(stage.Player.IsBound);
        PlayerProxy proxy = stage.Player.Proxy;
        var page = host.MainWindow.Page!;
        // The proxy wraps the very node that is in the window's document.
        Assert.Equal(page.MutableNodeOf(page.FindElement("player")).Key, proxy.Element.Key);
        Assert.Equal("x-player", proxy.Element.LocalName);
        // One object per node, however often it is asked for.
        Assert.Same(proxy, stage.Player.Proxy);
        Assert.Equal(1, hook.ProxiesMade);

        // The template subscribed to the proxy's C# events: they reach the component's handlers.
        proxy.RaiseTime(42.5);
        Assert.Equal(42.5, stage.Seconds);
        Assert.False(stage.IsReady);
        proxy.RaiseReady();
        Assert.True(stage.IsReady);

        // An element without a typed proxy still takes DOM-style events through the hook.
        int raw = hook.Events.TargetOf(page.MutableNodeOf(page.FindElement("raw")));
        hook.Events.Raise(new DomEvent("thing-happened") { Target = raw });
        Assert.Equal(1, stage.Raw);
        Assert.Contains("x-raw thing-happened", hook.Listeners);
    }

    [Fact]
    public void WithoutAHookACustomElementsPropertyFailsAndNamesTheHook()
    {
        var ex = Assert.ThrowsAny<Exception>(() =>
        {
            using var host = Open(new Stage(), null);
            host.Step(0);
        });
        Assert.Contains("ElementInterop", Flatten(ex));
    }

    [Fact]
    public void AHookThatLeavesGetProxyAtItsDefaultLeavesTypedElementsFailingWithAClearMessage()
    {
        // The template subscribes to the proxy's events, so the window fails when it mounts.
        var ex = Assert.ThrowsAny<Exception>(() =>
        {
            using var host = Open(new Stage(), new PlainHook());
            host.Step(0);
        });
        Assert.Contains("provides no element proxies", Flatten(ex));
    }

    private static string Flatten(Exception e) => e.InnerException is null ? e.Message : e.Message + " / " + Flatten(e.InnerException);

    /// <summary>A proxy that counts how many are alive: made by the hook, disposed by the host when its element goes.</summary>

    private sealed class RowHook : IElementInterop
    {
        public void Attach(IElementEvents events)
        {
        }

        public void SetProperty(MutableNode element, string name, object? value)
        {
        }

        public void AddListener(MutableNode element, string type)
        {
        }

        public void RemoveListener(MutableNode element, string type)
        {
        }

        public object GetProxy(MutableNode element, string tag) => new RowProxy();
    }

    [Fact]
    public void ProxiesOfRemovedElementsAreDroppedSoAKeyedListDoesNotGrowTheCache()
    {
        RowProxy.Live = 0;
        var rows = new Rows();
        using var host = AppHost.Create(new AppOptions(rows) { Backend = PlatformBackendKind.Headless, UseGpu = false, ElementInterop = new RowHook() });
        host.Step(0);
        var peak = 0;
        for (var i = 0; i < 40; i++)
        {
            // Three rows on screen at any time; each step adds one new row and removes the oldest.
            rows.Items = [i, i + 1, i + 2];
            host.Step(0);
            peak = Math.Max(peak, RowProxy.Live);
        }

        Assert.Equal(3, RowProxy.Live);
        Assert.True(peak <= 4, $"peak {peak}");
        rows.Items = [];
        host.Step(0);
        Assert.Equal(0, RowProxy.Live);
    }

    private sealed class PlainHook : IElementInterop
    {
        public void Attach(IElementEvents events)
        {
        }

        public void SetProperty(MutableNode element, string name, object? value)
        {
        }

        public void AddListener(MutableNode element, string type)
        {
        }

        public void RemoveListener(MutableNode element, string type)
        {
        }
    }
}
