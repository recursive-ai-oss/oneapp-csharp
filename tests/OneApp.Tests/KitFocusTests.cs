#if ONEAPP_HARNESS
using System.Text.Json;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// Where focus is after a kit overlay is opened from the keyboard in a native window. The first control is a button on purpose: a control with a
/// bound value makes the page take the commit on its own, which hides a focus query that does not.
/// </summary>
[Collection("Harness listeners")]
public sealed class KitFocusTests : IDisposable
{
    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Theory]
    [InlineData("popover")]
    [InlineData("dialog")]
    [InlineData("sheet")]
    [InlineData("drawer")]
    public void OpeningFromTheKeyboardFocusesTheFirstControl(string kind)
    {
        using var host = AppHost.Create(new AppOptions(new KitFocus())
        {
            Title = "Kit focus",
            Width = 800,
            Height = 600,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Harness = "unix:" + _harness.SocketPath("focus"),
        });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("focus", JsonSerializer.Serialize(new { selector = $"#{kind}-open" }));
            await s.Call("press", """{"keys":"Enter"}""");
            var r = await s.Call("query", JsonSerializer.Serialize(new { selector = $"#{kind}-first, :focus, [role=dialog]" }));
            var matches = r.Json.GetProperty("matches").EnumerateArray().ToList();
            Assert.True(
                matches.Any(m => m.GetProperty("focused").GetBoolean() && m.GetProperty("attributes").TryGetProperty("id", out var id) && id.GetString() == $"{kind}-first"),
                r.Json.ToString());
            return 0;
        });
    }
}
#endif
