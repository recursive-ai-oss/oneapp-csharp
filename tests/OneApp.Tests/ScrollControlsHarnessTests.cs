#if ONEAPP_HARNESS
using System.Text.Json;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The a11y verb lists a scroll container's parts with the roles a browser exposes: a navigation of links by default, a tab list of tabs with
/// the current origin as the only tabpanel in tabs mode.</summary>
[Collection("Harness listeners")]
public sealed class ScrollControlsHarnessTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "u" + Guid.NewGuid().ToString("N")[..8]);

    public ScrollControlsHarnessTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // One line of style: a raw string line that starts with # would read as a preprocessor directive in a build without the harness.
    private static string Page(string mode) => ("<!doctype html><html><head><style>body{margin:0;font:14px/20px sans-serif}"
        + "#s{width:200px;height:100px;overflow:auto;scroll-marker-group:MODE}#s::scroll-marker-group{display:flex;gap:4px;height:24px}"
        + "#s::scroll-button(block-end){content:\"Down\";width:40px;height:24px}#s div{height:80px}#s div::scroll-marker{display:block;min-width:20px;height:20px}"
        + "#s div:nth-child(1)::scroll-marker{content:\"One\"}#s div:nth-child(2)::scroll-marker{content:\"Two\"}"
        + "</style></head><body><div id=\"s\"><div>a</div><div>b</div></div></body></html>")
        .Replace("MODE", mode, StringComparison.Ordinal);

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

    private static string Role(JsonElement n) => n.GetProperty("role").GetString()!;

    [Theory]
    [InlineData("before")]
    [InlineData("before tabs")]
    public void TheTreeShowsTheRolesOfTheMode(string mode)
    {
        var tabs = mode.EndsWith("tabs", StringComparison.Ordinal);
        using var host = AppHost.Create(new AppOptions(Page(mode))
        {
            Width = 300,
            Height = 200,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Harness = "unix:" + Path.Combine(_dir, "app.sock"),
        });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            var nodes = Walk((await s.Call("a11y")).Json).ToList();
            var roles = nodes.Select(Role).ToList();
            Assert.Contains(tabs ? "tablist" : "navigation", roles);
            Assert.Equal(2, roles.Count(r => r == (tabs ? "tab" : "link")));
            Assert.Contains("button", roles);
            // The group and the button stand beside the container, ahead of it, as siblings, and the container holds only its content.
            var parent = nodes.First(n => n.TryGetProperty("children", out var k) && k.EnumerateArray().Any(c => c.TryGetProperty("element", out var e) && e.GetString()!.StartsWith("div#s", StringComparison.Ordinal)));
            var siblings = parent.GetProperty("children").EnumerateArray().Select(c => c.TryGetProperty("element", out var e) && e.GetString()!.StartsWith("div#s", StringComparison.Ordinal) ? "#s" : Role(c)).ToList();
            Assert.Equal([tabs ? "tablist" : "navigation", "button", "#s"], siblings);
            var container = parent.GetProperty("children").EnumerateArray().Single(c => c.TryGetProperty("element", out var e) && e.GetString()!.StartsWith("div#s", StringComparison.Ordinal));
            Assert.DoesNotContain(Walk(container).Skip(1), n => Role(n) is "button" or "navigation" or "tablist" or "tab" or "link");
            var selected = nodes.Where(n => n.TryGetProperty("selected", out var v) && v.GetBoolean()).ToList();
            if (tabs)
            {
                Assert.Equal("One", Assert.Single(selected).GetProperty("name").GetString());
                // Only the current origin stays, as a tabpanel.
                var panel = Assert.Single(nodes, n => Role(n) == "tabpanel");
                Assert.Equal("a", Walk(panel).First(n => Role(n) == "text").GetProperty("name").GetString());
                Assert.DoesNotContain(nodes, n => Role(n) == "text" && n.GetProperty("name").GetString() == "b");
            }
            else
            {
                Assert.Empty(selected);
                Assert.DoesNotContain("tabpanel", roles);
                Assert.Contains(nodes, n => Role(n) == "text" && n.GetProperty("name").GetString() == "b");
            }

            return 0;
        });
    }
}
#endif
