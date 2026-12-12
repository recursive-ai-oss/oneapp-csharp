#if ONEAPP_HARNESS
using System.Text;
using OnePlatform;

namespace OneApp.Tests;

[CollectionDefinition("Process-wide memory", DisableParallelization = true)]
public sealed class ProcessWideMemory;

/// <summary>
/// The <c>memory</c> verb, and a budget for what a page with a long list keeps once the idle trim has run. The budget reads the process-wide managed
/// counters, so every other test's pages and allocations count in it: the collection runs alone, after the parallel ones have finished.
/// </summary>
[Collection("Process-wide memory")]
public sealed class MemoryVerbTests
{
    // Managed bytes a 5,000-row list laid out in a window adds to the process, alive after a full collection. The
    // page, its display list and the engine's tables are in it; the layout kept only to make the next change quick is not, once the trim has
    // run. Measured 80 MB with the trim and about 105 MB without it, so the budget fails when the trim stops releasing what it releases today.
    private const long ManagedBudgetBytes = 92L << 20;

    [Fact]
    public void ALongListKeepsLittleOnceTheIdleTrimHasRun()
    {
        var html = new StringBuilder("<body style='margin:0'><div style='height:400px;overflow:auto'>");
        for (var i = 0; i < 5000; i++)
        {
            html.Append("<div style='display:flex;gap:8px'><b>Item number ").Append(i).Append("</b><span>detail ").Append(i % 97).Append("</span><button>Open</button></div>");
        }

        html.Append("</div></body>");
        // What the process held before the page, so the budget is for the page and does not move with what other tests left in the process.
        var before = GC.GetTotalMemory(true);
        var clock = 1000.0;
        using var host = AppHost.Create(new AppOptions(html.ToString())
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 800,
            Height = 600,
            Harness = "unix:auto",
        });
        host.TimeSource = () => clock;
        host.Step(0);
        // Every turn of the loop moves the page's clock six seconds on, so the page is still for longer than the default trim delay.
        HarnessTests.Drive(host, null, async s =>
        {
            var json = (await s.Call("memory", """{"collect":true}""")).Json;
            Assert.True(json.GetProperty("rssBytes").GetInt64() > 0);
            var managed = json.GetProperty("managed");
            Assert.True(managed.GetProperty("committedBytes").GetInt64() >= managed.GetProperty("heapBytes").GetInt64());
            Assert.True(managed.GetProperty("gen2").GetInt32() >= 1);
            var live = managed.GetProperty("allocatedBytes").GetInt64() - before;
            Assert.True(live < ManagedBudgetBytes, $"a 5,000-row page keeps {live >> 20} MB of managed memory more than the process held before it, after the trim; the budget is {ManagedBudgetBytes >> 20} MB");
            return 0;
        }, h =>
        {
            clock += 6000;
            h.Step(0);
        });
    }
}
#endif
