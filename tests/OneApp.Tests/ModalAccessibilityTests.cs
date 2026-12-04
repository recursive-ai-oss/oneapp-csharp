#if ONEAPP_HARNESS
using System.Text.Json;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>While a dialog with aria-modal="true" is open, the accessibility tree has only the dialog, and the page comes back when it closes (WAI-ARIA 1.2, aria-modal).</summary>
[Collection("Harness listeners")]
public sealed class ModalAccessibilityTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "t" + Guid.NewGuid().ToString("N")[..8]);

    public ModalAccessibilityTests() => Directory.CreateDirectory(_dir);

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

    private static List<string> Names(JsonElement tree) =>
        Walk(tree).Select(n => n.TryGetProperty("name", out var s) ? s.GetString() ?? "" : "").Where(s => s.Length > 0).ToList();

    private (List<string> Before, List<string> Open, List<string> After) Run(string open, string close, string dialogName)
    {
        using var host = AppHost.Create(new AppOptions(new ModalProbe())
        {
            Width = 600,
            Height = 400,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Harness = "unix:" + Path.Combine(_dir, "app.sock"),
        });
        host.Step(0);
        return HarnessTests.Drive(host, null, async s =>
        {
            var before = Names((await s.Call("a11y")).Json);
            Assert.False((await s.Call("click", $$"""{"selector":"{{open}}"}""")).IsError);
            await s.Call("wait", $$"""{"selector":"{{close}}"}""");
            var inside = Names((await s.Call("a11y")).Json);
            Assert.False((await s.Call("click", $$"""{"selector":"{{close}}"}""")).IsError);
            await s.Call("wait", """{"ms":100}""");
            var after = Names((await s.Call("a11y")).Json);
            return (before, inside, after);
        });
    }

    [Theory]
    [InlineData("#open-kit", "#in-kit", "Kit dialog", "Inside kit")]
    [InlineData("#open-alert", "#in-alert", "Alert dialog", "Inside alert")]
    [InlineData("#open-plain", "#in-plain", "Plain dialog", "Inside plain")]
    public void OnlyTheOpenDialogIsInTheTreeAndThePageComesBack(string open, string close, string dialog, string button)
    {
        var (before, during, after) = Run(open, close, dialog);
        Assert.Contains("Behind", before);
        Assert.Contains("One", before);
        Assert.Contains(dialog, during);
        Assert.Contains(button, during);
        Assert.DoesNotContain("Behind", during);
        Assert.DoesNotContain("One", during);
        Assert.DoesNotContain("Open kit", during);
        Assert.Contains("Behind", after);
        Assert.Contains("Sections", after);
        Assert.DoesNotContain(dialog, after);
    }
}
#endif
