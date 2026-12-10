#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The kit's components that are not selectable text in the design the kit follows say so in their own CSS: <c>user-select: none</c> on label, avatar, button, select trigger and items, menu items and toasts; badge, tabs and plain text stay selectable.</summary>
[Collection("Harness listeners")]
public sealed class KitUserSelectTests : IDisposable
{
    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void KitComponentsMatchTheRenderedDesign()
    {
        var text = new KitText();
        using var host = AppHost.Create(new AppOptions(text)
        {
            Title = "Kit text",
            Width = 600,
            Height = 500,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Harness = "unix:" + _harness.SocketPath("kit"),
        });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            async Task<string?> Computed(string selector)
            {
                var r = await s.Call("computed_style", $$"""{"selector":"{{selector}}","properties":["user-select"]}""");
                Assert.False(r.IsError, selector + ": " + r.Json);
                return r.Json.GetProperty("values").GetProperty("user-select").GetString();
            }

            Assert.Equal("auto", await Computed("#plain"));
            Assert.Equal("none", await Computed("label"));
            Assert.Equal("none", await Computed(".avatar"));
            Assert.Equal("none", await Computed("#btn"));
            Assert.Equal("none", await Computed("#fruit"));
            Assert.Equal("auto", await Computed(".badge"));
            Assert.Equal("auto", await Computed("[role=tab]"));

            await s.Call("click", """{"selector":"#fruit"}""");
            Assert.Equal("none", await Computed("[data-slot=select-item]"));
            await s.Call("press", """{"keys":"Escape"}""");
            var open = await s.Call("click", """{"selector":"#menu-trigger"}""");
            Assert.False(open.IsError, open.Json.ToString());
            Assert.Equal("none", await Computed("[data-slot=dropdown-menu-item]"));
            return 0;
        });

        text.Messages.Show("Saved");
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            var r = await s.Call("computed_style", """{"selector":"[data-slot=toast]","properties":["user-select"]}""");
            Assert.Equal("none", r.Json.GetProperty("values").GetProperty("user-select").GetString());
            return 0;
        });
    }
}
#endif
