#if ONEAPP_HARNESS
namespace OneApp.Tests;

/// <summary>The edit-menu harness verbs: a long press as a finger gives it, the handles, and picking from the menu that opens.</summary>
[Collection("Harness listeners")]
public sealed class EditMenuVerbTests : IDisposable
{
    private const string Page = """
        <body style="margin:0;font:16px/20px sans-serif">
        <p id="intro" style="margin:0;padding:10px">The quick brown fox jumps.</p>
        <input id="name" value="hello world" style="margin:10px;width:200px">
        </body>
        """;

    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void LongPressShowsHandlesAndTheMenuAndChoosingCopyFillsTheClipboard()
    {
        using var host = _harness.Start(html: Page);
        var captures = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "edit-menu");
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

            await Say("clipboard", """{"set":"before"}""");
            var press = await Say("long_press", """{"x":20,"y":20}""");
            Assert.False(press.IsError, press.Json.ToString());
            var edit = press.Json.GetProperty("edit");
            Assert.Equal("text", edit.GetProperty("kind").GetString());
            Assert.Equal("The", edit.GetProperty("selectedText").GetString());
            Assert.True(edit.GetProperty("handlesShown").GetBoolean());
            Assert.True(edit.GetProperty("menuOpen").GetBoolean());
            var labels = edit.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("label").GetString()).ToArray();
            Assert.Equal(["Copy", "Select All"], labels);
            var shot = Path.Combine(captures, "long-press-text.png");
            Assert.False((await Say("capture", $$"""{"source":"raster","path":"{{shot.Replace("\\", "\\\\")}}"}""")).IsError);

            var chose = await Say("edit_menu", """{"action":"choose","item":"copy"}""");
            Assert.False(chose.IsError, chose.Json.ToString());
            Assert.False(chose.Json.GetProperty("menuOpen").GetBoolean());
            Assert.Equal("The", (await Say("clipboard")).Json.GetProperty("text").GetString());

            var right = await Say("click", """{"selector":"#name","button":"right"}""");
            Assert.False(right.IsError, right.Json.ToString());
            var menu = (await Say("edit_menu")).Json;
            Assert.True(menu.GetProperty("menuOpen").GetBoolean());
            Assert.Equal("field", menu.GetProperty("kind").GetString());
            Assert.Equal("Undo", menu.GetProperty("items")[0].GetProperty("label").GetString());
            var shot2 = Path.Combine(captures, "right-click-field.png");
            Assert.False((await Say("capture", $$"""{"source":"raster","path":"{{shot2.Replace("\\", "\\\\")}}"}""")).IsError);
            var all = (await Say("edit_menu", """{"action":"choose","item":"Select All"}""")).Json;
            Assert.Equal("hello world", all.GetProperty("selectedText").GetString());
            var nothing = await Say("edit_menu", """{"action":"choose","item":"Copy"}""");
            Assert.True(nothing.IsError);
            return 0;
        });
        File.WriteAllLines(Path.Combine(captures, "transcript.txt"), transcript);
    }
}
#endif
