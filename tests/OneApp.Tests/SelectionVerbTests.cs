#if ONEAPP_HARNESS
namespace OneApp.Tests;

/// <summary>Selecting and copying page text over the harness: the drag, selection and clipboard verbs and the keys, as a test drives them.</summary>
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
        var transcript = new List<string>();
        HarnessTests.Drive(host, null, async s =>
        {
            async Task<(bool IsError, System.Text.Json.JsonElement Json, bool HasImage)> Say(string verb, string args = "{}")
            {
                var r = await s.Call(verb, args);
                transcript.Add($"> {verb} {args}\n< {(r.IsError ? "ERROR " : "")}{r.Json}");
                return r;
            }

            // Find a phrase by text, select it, and read the selection back.
            var q = (await Say("selection", """{"action":"select","text":"quick brown fox"}""")).Json;
            Assert.Equal("quick brown fox", q.GetProperty("text").GetString());
            await Say("selection", """{"action":"clear"}""");

            // Drag from the start of the first paragraph to the end of the second, as a person would.
            var drag = await Say("drag", """{"selector":"#intro","toSelector":"#more"}""");
            Assert.False(drag.IsError, drag.Json.ToString());
            var got = (await Say("selection")).Json;
            Assert.Equal("The quick brown fox jumps over the lazy dog. A second sentence follows here.\n\nAnother paragraph with bold words.", got.GetProperty("text").GetString());
            Assert.False(got.GetProperty("collapsed").GetBoolean());
            Assert.Equal("p#intro (text)", got.GetProperty("anchor").GetProperty("node").GetString());

            var shot = Path.Combine(captures, "drag-selected.png");
            var cap = await Say("capture", $$"""{"source":"raster","path":"{{shot.Replace("\\", "\\\\")}}"}""");
            Assert.False(cap.IsError, cap.Json.ToString());

            await Say("clipboard", """{"set":"before"}""");
            var press = await Say("press", OperatingSystem.IsMacOS() ? """{"keys":"Meta+C"}""" : """{"keys":"Ctrl+C"}""");
            Assert.False(press.IsError, press.Json.ToString());
            var clip = (await Say("clipboard")).Json;
            Assert.True(clip.GetProperty("available").GetBoolean());
            Assert.Equal(got.GetProperty("text").GetString(), clip.GetProperty("text").GetString());

            var clear = (await Say("selection", """{"action":"clear"}""")).Json;
            Assert.Equal("", clear.GetProperty("text").GetString());
            var all = (await Say("selection", """{"action":"all"}""")).Json;
            Assert.Contains("Another paragraph", all.GetProperty("text").GetString());
            var missing = await Say("selection", """{"action":"select","text":"no such words"}""");
            Assert.True(missing.IsError);
            return 0;
        });
        File.WriteAllLines(Path.Combine(captures, "transcript.txt"), transcript);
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

    [Fact]
    public void ComputedStyleReportsUserSelectAndASelectionSkipsNoneText()
    {
        const string page = """
            <body style="margin:0;font:16px/20px sans-serif">
            <p id="a" style="margin:0;padding:10px">alpha beta</p>
            <p id="tool" style="margin:0;padding:10px;user-select:none">toolbar words <b id="inner">inside</b></p>
            <p id="c" style="margin:0;padding:10px">gamma delta</p>
            <select id="pick"><option>one</option></select>
            </body>
            """;
        using var host = _harness.Start(html: page);
        HarnessTests.Drive(host, null, async s =>
        {
            async Task<string?> Computed(string selector) =>
                (await s.Call("computed_style", $$"""{"selector":"{{selector}}","properties":["user-select"]}""")).Json.GetProperty("values").GetProperty("user-select").GetString();

            Assert.Equal("auto", await Computed("#a"));
            Assert.Equal("none", await Computed("#tool"));
            // A select computes to auto, as in Chrome.
            Assert.Equal("auto", await Computed("#pick"));

            var drag = await s.Call("drag", """{"selector":"#a","toSelector":"#c"}""");
            Assert.Equal("alpha beta\n\ngamma delta", drag.Json.GetProperty("selectedText").GetString());
            // A press that starts on the unselectable text selects nothing and leaves the selection as it was.
            var press = await s.Call("drag", """{"selector":"#tool","toSelector":"#tool"}""");
            Assert.Equal("alpha beta\n\ngamma delta", press.Json.GetProperty("selectedText").GetString());
            return 0;
        });
    }
}
#endif
