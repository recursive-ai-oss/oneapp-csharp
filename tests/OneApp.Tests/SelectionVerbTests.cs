#if ONEAPP_HARNESS
namespace OneApp.Tests;

/// <summary>Selecting and copying page text over the harness: the drag, selection and clipboard verbs and the keys, as an agent drives them.</summary>
[Collection("Harness listeners")]
public sealed class SelectionVerbTests : IDisposable
{
    private const string Page = """
        <body style="margin:0;font:16px/20px sans-serif">
        <p id="intro" style="margin:0;padding:10px">The quick brown fox jumps over the lazy dog. A second sentence follows here.</p>
        <p id="more" style="margin:0;padding:10px">Another paragraph with <b>bold</b> words.</p>
        </body>
        """;

    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void DragSelectCopyAndReadTheClipboard()
    {
        using var host = _harness.Start(html: Page);
        var captures = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "selection");
        Directory.CreateDirectory(captures);
        HarnessTests.Drive(host, null, async s =>
        {
            // Select "quick brown fox" by dragging from just before it to just after it.
            var q = (await s.Call("selection", """{"action":"select","text":"quick brown fox"}""")).Json;
            Assert.Equal("quick brown fox", q.GetProperty("text").GetString());
            await s.Call("selection", """{"action":"clear"}""");

            var drag = await s.Call("drag", """{"selector":"#intro","toSelector":"#more"}""");
            Assert.False(drag.IsError, drag.Json.ToString());
            var got = (await s.Call("selection")).Json;
            Assert.Equal("The quick brown fox jumps over the lazy dog. A second sentence follows here.\n\nAnother paragraph with bold words.", got.GetProperty("text").GetString());
            Assert.False(got.GetProperty("collapsed").GetBoolean());
            Assert.Equal("p#intro (text)", got.GetProperty("anchor").GetProperty("node").GetString());

            var shot = Path.Combine(captures, "drag-selected.png");
            var cap = await s.Call("capture", $$"""{"source":"raster","path":"{{shot.Replace("\\", "\\\\")}}"}""");
            Assert.False(cap.IsError, cap.Json.ToString());

            await s.Call("clipboard", """{"set":"before"}""");
            var press = await s.Call("press", OperatingSystem.IsMacOS() ? """{"keys":"Meta+C"}""" : """{"keys":"Ctrl+C"}""");
            Assert.False(press.IsError, press.Json.ToString());
            var clip = (await s.Call("clipboard")).Json;
            Assert.True(clip.GetProperty("available").GetBoolean());
            Assert.Equal(got.GetProperty("text").GetString(), clip.GetProperty("text").GetString());

            var clear = (await s.Call("selection", """{"action":"clear"}""")).Json;
            Assert.Equal("", clear.GetProperty("text").GetString());
            var all = (await s.Call("selection", """{"action":"all"}""")).Json;
            Assert.Contains("Another paragraph", all.GetProperty("text").GetString());
            var missing = await s.Call("selection", """{"action":"select","text":"no such words"}""");
            Assert.True(missing.IsError);
            return 0;
        });
    }

    [Fact]
    public void DraggingAcrossASingleSentenceSelectsJustThatLine()
    {
        using var host = _harness.Start(html: Page);
        HarnessTests.Drive(host, null, async s =>
        {
            var first = await s.Call("drag", """{"selector":"#more","toSelector":"#more"}""");
            Assert.Equal("Another paragraph with bold words.", first.Json.GetProperty("selectedText").GetString());
            return 0;
        });
    }
}
#endif
