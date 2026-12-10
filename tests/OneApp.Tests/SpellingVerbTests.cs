#if ONEAPP_HARNESS
using OnePlatform.Spelling;

namespace OneApp.Tests;

/// <summary>The way an agent spell checks: type, see the marks, right-click one, pick a suggestion, undo. Skips without an English dictionary.</summary>
[Collection("Harness listeners")]
public sealed class SpellingVerbTests : IDisposable
{
    private const string Page = """
        <body style="margin:0;font:16px/20px sans-serif;background:#fff">
        <input id="name" style="margin:10px;width:260px">
        <textarea id="notes" style="margin:10px;width:260px;height:70px;display:block"></textarea>
        </body>
        """;

    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void TypedMisspellingsAreMarkedTheMenuOffersSuggestionsAndAPickReplacesAndUndoRestores()
    {
        Assert.SkipUnless(SpellChecker.IsAvailable && SpellChecker.AvailableLanguages().Any(l => l.StartsWith("en", StringComparison.OrdinalIgnoreCase)), "no English spelling dictionary is installed here");
        using var host = _harness.Start(html: Page);
        var captures = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "spelling");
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

            async Task Shot(string name) =>
                Assert.False((await Say("capture", $$"""{"source":"raster","path":"{{Path.Combine(captures, name).Replace("\\", "\\\\")}}"}""")).IsError);

            Assert.False((await Say("type", """{"selector":"#name","text":"Thiss is a tset "}""")).IsError);
            System.Text.Json.JsonElement spelling = default;
            for (var i = 0; i < 50; i++)
            {
                spelling = (await Say("spelling")).Json;
                if (spelling.GetProperty("misspelled").GetArrayLength() >= 2)
                {
                    break;
                }

                await Task.Delay(100);
            }

            Assert.Equal("active", spelling.GetProperty("state").GetString());
            var words = spelling.GetProperty("misspelled").EnumerateArray().Select(m => m.GetProperty("word").GetString()).ToArray();
            Assert.Equal(["Thiss", "tset"], words);
            await Shot("marked.png");

            var tset = spelling.GetProperty("misspelled").EnumerateArray().First(m => m.GetProperty("word").GetString() == "tset");
            var (x, y) = (tset.GetProperty("x").GetDouble(), tset.GetProperty("y").GetDouble());
            Assert.False((await Say("click", $$"""{"x":{{x}},"y":{{y}},"button":"right"}""")).IsError);
            System.Text.Json.JsonElement menu = default;
            for (var i = 0; i < 50; i++)
            {
                menu = (await Say("edit_menu")).Json;
                if (menu.GetProperty("menuOpen").GetBoolean())
                {
                    break;
                }

                await Task.Delay(100);
            }

            var labels = menu.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("label").GetString()).ToArray();
            Assert.Equal("tset", menu.GetProperty("selectedText").GetString());
            Assert.Contains("test", labels.Take(Array.IndexOf(labels, "Add to dictionary")));
            await Shot("menu.png");

            Assert.False((await Say("edit_menu", """{"action":"choose","item":"test"}""")).IsError);
            Assert.Contains("Thiss is a test ", (await Say("query", """{"selector":"#name"}""")).Json.ToString());
            await Shot("replaced.png");

            Assert.False((await Say("press", """{"keys":"Ctrl+Z"}""")).IsError);
            await Shot("undone.png");
            Assert.Contains("Thiss is a tset ", (await Say("query", """{"selector":"#name"}""")).Json.ToString());
            return 0;
        });
        File.WriteAllLines(Path.Combine(captures, "transcript.txt"), transcript);
    }
}
#endif
