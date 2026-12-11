#if ONEAPP_HARNESS
using System.Text.Json;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The a11y verb states position in a set and grid indexes, so a list that shows a window of its rows can be judged.</summary>
[Collection("Harness listeners")]
public sealed class GridFactsTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "t" + Guid.NewGuid().ToString("N")[..8]);

    public GridFactsTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static IEnumerable<JsonElement> Walk(JsonElement node)
    {
        yield return node;
        if (node.TryGetProperty("children", out var kids))
        {
            foreach (var n in kids.EnumerateArray().SelectMany(Walk))
            {
                yield return n;
            }
        }
    }

    [Fact]
    public void PositionAndGridIndexesAreListed()
    {
        using var host = AppHost.Create(new AppOptions(new GridProbe())
        {
            Width = 600,
            Height = 400,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Harness = "unix:" + Path.Combine(_dir, "app.sock"),
        });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            var nodes = Walk((await s.Call("a11y")).Json).ToList();
            var six = nodes.First(n => n.TryGetProperty("element", out var e) && e.GetString()!.Contains("#r6"));
            Assert.Equal(6, six.GetProperty("posinset").GetInt32());
            Assert.Equal(400, six.GetProperty("setsize").GetInt32());
            var grid = nodes.First(n => n.TryGetProperty("element", out var e) && e.GetString()!.Contains("#g"));
            Assert.Equal(1000, grid.GetProperty("rowcount").GetInt32());
            Assert.Equal(3, grid.GetProperty("colcount").GetInt32());
            var row = nodes.First(n => n.TryGetProperty("element", out var e) && e.GetString()!.Contains("#gr"));
            Assert.Equal(7, row.GetProperty("rowindex").GetInt32());
            var cell = nodes.First(n => n.TryGetProperty("element", out var e) && e.GetString()!.Contains("#gc"));
            Assert.Equal(2, cell.GetProperty("colindex").GetInt32());
            Assert.False(cell.TryGetProperty("rowindex", out _));
            return 0;
        });
    }
}
#endif
