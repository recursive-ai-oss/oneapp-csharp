using OnePlatform;
using RecursiveAI.OneHtml.Mutation;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>Typed property values and typed element proxies reach a window's custom-element hook.</summary>
public sealed class ElementProxyTests
{
    /// <summary>A hook as a script runtime would write it: it records what it is told and gives out one proxy per node.</summary>
    private sealed class Hook : IElementInterop, IElementProxyHost
    {
        public IElementEvents Events = null!;
        public readonly List<(string Element, string Name, object? Value)> Sets = [];
        public readonly Dictionary<int, PlayerProxy> Players = [];
        public readonly List<string> Created = [];
        public readonly List<string> Listeners = [];

        public void Attach(IElementEvents events) => Events = events;

        public void SetProperty(MutableNode element, string name, object? value) => Sets.Add((element.LocalName, name, value));

        public void ElementCreated(MutableNode element) => Created.Add(element.LocalName + "#" + Events.TargetOf(element));

        public void AddListener(MutableNode element, string type) => Listeners.Add(element.LocalName + " " + type);

        public void RemoveListener(MutableNode element, string type)
        {
        }

        public object GetProxy(int node, string tag)
        {
            if (tag != "x-player")
            {
                throw new InvalidOperationException("no proxy for " + tag);
            }

            if (!Players.TryGetValue(node, out PlayerProxy? p))
            {
                Players[node] = p = new PlayerProxy();
            }

            return p;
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
    public void TheHookIsTheProxyHostSoRefResolvesAndACSharpEventReachesTheHandler()
    {
        var hook = new Hook();
        var stage = new Stage();
        using var host = Open(stage, hook);
        host.Step(0);

        Assert.True(stage.Player.IsBound);
        PlayerProxy proxy = stage.Player.Proxy;
        Assert.Same(hook.Players[stage.Player.Node], proxy);
        Assert.Contains("x-player#" + stage.Player.Node, hook.Created);

        proxy.RaiseTime(42.5);
        Assert.Equal(42.5, stage.Seconds);
        Assert.False(stage.IsReady);
        proxy.RaiseReady();
        Assert.True(stage.IsReady);

        // An element without a typed proxy still takes DOM-style events through the hook.
        int raw = hook.Events.TargetOf(host.MainWindow.Page!.MutableNodeOf(host.MainWindow.Page!.FindElement("raw")));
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
    public void AHookThatIsNotAProxyHostLeavesTypedElementsFailing()
    {
        var ex = Assert.ThrowsAny<Exception>(() =>
        {
            using var host = Open(new Stage(), new PlainHook());
            host.Step(0);
        });
        Assert.Contains("provides no element proxies", Flatten(ex));
    }

    private static string Flatten(Exception e) => e.InnerException is null ? e.Message : e.Message + " / " + Flatten(e.InnerException);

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
