#if ONEAPP_HARNESS
using System.Text.Json;

namespace OneApp.Tests;

/// <summary>What a person changed in a form control is what the accessibility tree says.</summary>
[Collection("Harness listeners")]
public sealed class LiveAccessibilityStateTests : IDisposable
{
    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void TheTreeReportsAClickedCheckboxAndAMovedSlider()
    {
        using var host = _harness.Start(html: "<body><input id=c type=checkbox aria-label=agree><input id=r type=range min=0 max=10 value=3 aria-label=level></body>");
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("click", "{\"selector\":\"#c\"}");
            await s.Call("click", "{\"selector\":\"#r\"}");
            await s.Call("press", "{\"keys\":\"End\"}");
            var box = (await s.Call("a11y", "{\"selector\":\"#c\"}")).Json;
            Assert.Equal("true", box.GetProperty("checked").GetString());
            var range = (await s.Call("a11y", "{\"selector\":\"#r\"}")).Json;
            Assert.Equal("10", range.GetProperty("value").GetString());
            Assert.Equal(10, range.GetProperty("valueNow").GetDouble());
            return 0;
        });
    }
}
#endif
