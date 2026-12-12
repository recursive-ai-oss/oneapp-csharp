#if ONEAPP_HARNESS
using System.Text.Json;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// A popup of the kit (select, dropdown menu, combobox, tooltip, popover) opened inside a dialog, an alert dialog or a sheet stays in the top
/// layer above the modal: it takes clicks and changes the page's state. Driven through the harness as a person would, with a capture each.
/// </summary>
[Collection("Harness listeners")]
public sealed class KitOverlaysInDialogsTests
{
    private static string Captures(string name)
    {
        var dir = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "kit-overlays-in-dialogs");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    [Theory]
    [InlineData("open-dialog", "d")]
    [InlineData("open-alert", "a")]
    [InlineData("open-sheet", "s")]
    public void EveryPopupInsideAModalTakesClicksAndChangesState(string opener, string p)
    {
        using var host = AppHost.Create(new AppOptions(new KitOverlayDialogs()) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 760, Height = 640, Harness = "unix:auto" });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            async Task<JsonElement> Do(string verb, string json)
            {
                var r = await s.Call(verb, json);
                Assert.False(r.IsError, $"{verb} {json}: {r.Json}");
                return r.Json;
            }

            async Task<string> Out() => (await Do("page_text", $$"""{"selector":"#{{p}}-out"}""")).GetProperty("text").GetString()!;

            async Task<bool> Hovered(string selector) => (await Do("query", $$"""{"selector":{{JsonSerializer.Serialize(selector)}},"limit":1}""")).GetProperty("matches")[0].GetProperty("hovered").GetBoolean();

            async Task Shot(string name)
            {
                await Do("capture", $$"""{"source":"raster","path":{{JsonSerializer.Serialize(Captures($"{p}-{name}.png"))}}}""");
            }

            await Do("click", $$"""{"selector":"#{{opener}}"}""");
            await Shot("1-open");

            // Select: open the list, pick the second item.
            await Do("click", $$"""{"selector":"#{{p}}-fruit"}""");
            await Shot("2-select-open");
            await Do("click", """{"selector":"[data-slot=select-item]","index":1}""");
            Assert.Contains("fruit=banana", await Out());

            // Dropdown menu: open, pick Billing.
            await Do("click", $$"""{"selector":"#{{p}}-menu-trigger"}""");
            await Shot("3-menu-open");

            // The pointer over a menu item hovers the item and what is inside the top layer, never the page behind (:hover stops at the top-layer box).
            await Do("hover", """{"selector":"[data-slot=dropdown-menu-item]","index":0}""");
            Assert.True(await Hovered("[data-slot=dropdown-menu-item]"));
            Assert.False(await Hovered("body"));
            Assert.False(await Hovered("#" + opener));
            await Shot("3b-menu-hover");
            // Over the backdrop nothing is hovered at all.
            await Do("hover", """{"x":3,"y":400}""");
            Assert.False(await Hovered("body"));
            Assert.False(await Hovered("[data-slot=dropdown-menu-item]"));
            await Do("click", """{"selector":"[data-slot=dropdown-menu-item]","index":1}""");
            Assert.Contains("picked=billing", await Out());

            // Combobox: type to open, pick Astro.
            await Do("click", $$"""{"selector":"#{{p}}-combo"}""");
            await Shot("4-combo-open");
            await Do("click", """{"selector":"[data-slot=combobox-item]","index":1}""");
            Assert.Contains("framework=astro", await Out());

            // Tooltip: hover shows it above the modal.
            await Do("hover", $$"""{"selector":"#{{p}}-tip-trigger"}""");
            await Shot("5-tooltip");
            var tip = await Do("query", """{"selector":"[data-slot=tooltip-content]"}""");
            Assert.NotEqual(0, tip.GetProperty("count").GetInt32());

            // Popover: open, click its button.
            await Do("click", $$"""{"selector":"#{{p}}-pop-trigger"}""");
            await Shot("6-popover-open");
            await Do("click", $$"""{"selector":"#{{p}}-pop-action"}""");
            Assert.Contains("picked=popover", await Out());
            await Shot("7-end");
            return 0;
        });
    }
}
#endif
