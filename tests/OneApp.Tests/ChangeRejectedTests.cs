using System.Reflection;
using OnePlatform;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A value the page cannot hold is refused on its own: the process goes on, the rest of the commit is applied, and the app is told.</summary>
public sealed class ChangeRejectedTests
{
    private static AppHost Open(Component root, List<ChangeRejectedEventArgs> seen) =>
        AppHost.Create(new AppOptions(root)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            ChangeRejected = (_, e) => seen.Add(e),
        });

    private static MutableNodeLike El(AppHost host, string id) => new(host, id);

    private readonly record struct MutableNodeLike(AppHost Host, string Id)
    {
        public string? Attribute(string name) => Host.MainWindow.Page!.MutableNodeOf(Host.MainWindow.Page.FindElement(Id)).GetAttribute(name);
    }

    [Fact]
    public void AnAttributeOverTheLimitIsRefusedAndTheRestOfTheBatchApplies()
    {
        var seen = new List<ChangeRejectedEventArgs>();
        var stage = new LimitsStage();
        using var host = Open(stage, seen);
        host.Step(0);
        var warned = 0;
        host.ChangeRejected += (_, _) => warned++;

        // One batch: the oversized value, then ordinary changes after it.
        stage.Context.Batch(() =>
        {
            stage.Blob = new string('x', 2 * 1024 * 1024);
            stage.Later = "changed";
        });
        host.Step(0);

        Assert.Equal("changed", host.TextOf("later"));
        Assert.Equal("small", El(host, "blob").Attribute("data-blob"));
        var one = Assert.Single(seen);
        Assert.Equal(1, warned);
        Assert.Equal(ChangeKind.SetAttribute, one.Kind);
        Assert.Equal("data-blob", one.Name);
        Assert.Equal(2 * 1024 * 1024, one.ValueLength);
        Assert.Equal("MaxValueLength", one.Limit);
        Assert.DoesNotContain("xxxx", one.Message, StringComparison.Ordinal);

        // Later state changes still apply, including a normal value for the attribute that was refused.
        stage.Blob = "next";
        stage.Later = "again";
        host.Step(0);
        Assert.Equal("again", host.TextOf("later"));
        Assert.Equal("next", El(host, "blob").Attribute("data-blob"));
        Assert.Single(seen);
    }

    [Fact]
    public void TextOverTheLimitKeepsItsPreviousText()
    {
        var seen = new List<ChangeRejectedEventArgs>();
        var stage = new LimitsStage();
        using var host = Open(stage, seen);
        host.Step(0);
        stage.Body = new string('y', 1024 * 1024 + 1);
        stage.Later = "after";
        host.Step(0);
        Assert.Equal("short", host.TextOf("body"));
        Assert.Equal("after", host.TextOf("later"));
        var one = Assert.Single(seen);
        Assert.Equal(ChangeKind.SetText, one.Kind);
        Assert.Null(one.Name);
        Assert.Equal("MaxValueLength", one.Limit);
    }

    [Fact]
    public void AValueOverTheLimitWhileMountingLeavesAnEmptyNodeAndTheRestOfThePage()
    {
        var seen = new List<ChangeRejectedEventArgs>();
        var stage = new LimitsStage { Body = new string('z', 2 * 1024 * 1024), Blob = new string('q', 2 * 1024 * 1024) };
        using var host = Open(stage, seen);
        host.Step(0);
        Assert.Equal("first", host.TextOf("later"));
        Assert.Equal("", host.TextOf("body"));
        Assert.Null(El(host, "blob").Attribute("data-blob"));
        Assert.Equal(2, seen.Count);
        stage.Later = "go on";
        host.Step(0);
        Assert.Equal("go on", host.TextOf("later"));
    }

    private sealed class ManyAttributes : Component
    {
        protected override void Build(Scope scope, int parent, int before)
        {
            var e = scope.Element("div");
            scope.Attr(e, "id", "many");
            for (var i = 0; i < 1030; i++)
            {
                scope.Attr(e, "data-a" + i, "v");
            }

            var after = scope.Element("p");
            scope.Attr(after, "id", "after");
            scope.Insert(after, scope.Text("still here"));
            scope.Insert(e, scope.Text("x"));
            scope.Insert(parent, e, before);
            scope.Insert(parent, after, before);
        }
    }

    [Fact]
    public void AttributesOverTheLimitPerElementAreRefusedOneByOne()
    {
        var seen = new List<ChangeRejectedEventArgs>();
        using var host = Open(new ManyAttributes(), seen);
        host.Step(0);
        Assert.Equal("still here", host.TextOf("after"));
        Assert.Equal(7, seen.Count);
        Assert.All(seen, r => Assert.Equal("MaxAttributesPerElement", r.Limit));
        Assert.Equal("v", El(host, "many").Attribute("data-a1022"));
        Assert.Null(El(host, "many").Attribute("data-a1023"));
    }

    [Fact]
    public void ABadScrollAlignmentIsRefusedNotThrown()
    {
        var seen = new List<ChangeRejectedEventArgs>();
        var stage = new LimitsStage();
        var host = new Components.ComponentHost(stage, rejected: seen.Add);
        // OneUI's own API cannot produce this text; a producer that builds change sets itself could.
        var make = typeof(ChangeSet).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Single();
        var set = (ChangeSet)make.Invoke([1L, new[] { new Change(ChangeKind.ScrollIntoView, 1, Name: "sideways", Value: "nearest") }]);
        host.Apply(set);
        var one = Assert.Single(seen);
        Assert.Equal(ChangeKind.ScrollIntoView, one.Kind);
        Assert.Equal("InvalidValue", one.Limit);
        stage.Later = "ok";
        host.Context.Commit();
        Assert.Single(seen);
    }
}
