#if ONEAPP_HARNESS
using OnePlatform.Spelling;

namespace OneApp.Tests;

/// <summary>The way a person spell checks: type, see the marks, right-click one, pick a suggestion, undo. Skips without an English dictionary.</summary>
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

    private static string CaptureArgs(string name)
    {
        var dir = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "spelling");
        Directory.CreateDirectory(dir);
        return $$"""{"source":"raster","path":"{{Path.Combine(dir, name).Replace("\\", "\\\\")}}"}""";
    }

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

    [Fact]
    public void TypingInAContenteditableKeepsTheMarksOfAnotherFieldInTheListOfMarkedWords()
    {
        Assert.SkipUnless(SpellChecker.IsAvailable && SpellChecker.AvailableLanguages().Any(l => l.StartsWith("en", StringComparison.OrdinalIgnoreCase)), "no English spelling dictionary is installed here");
        using var host = _harness.Start(html: """
            <body style="margin:0;font:16px/20px sans-serif;background:#fff">
            <input id="i" style="position:absolute;left:10px;top:10px;width:300px">
            <div id="c" contenteditable="true" style="position:absolute;left:10px;top:60px;width:300px;height:30px"></div>
            </body>
            """);
        HarnessTests.Drive(host, null, async s =>
        {
            async Task<System.Text.Json.JsonElement> Words(string word)
            {
                for (var i = 0; i < 60; i++)
                {
                    var j = (await s.Call("spelling")).Json;
                    if (j.GetProperty("misspelled").EnumerateArray().Any(m => m.GetProperty("word").GetString() == word))
                    {
                        return j;
                    }

                    await Task.Delay(100);
                }

                Assert.Fail($"'{word}' is not marked");
                return default;
            }

            Assert.False((await s.Call("type", """{"selector":"#i","text":"tset "}""")).IsError);
            await Words("tset");
            Assert.False((await s.Call("type", """{"selector":"#c","text":"Thiss "}""")).IsError);
            await Words("Thiss");
            Assert.False((await s.Call("capture", CaptureArgs("contenteditable-keeps-input-marks.png"))).IsError);
            var both = (await s.Call("spelling")).Json.GetProperty("misspelled").EnumerateArray().Select(m => m.GetProperty("word").GetString()).ToArray();
            Assert.Contains("tset", both);
            return 0;
        });
    }

    [Theory]
    [InlineData("<div lang=\"tlh\"><textarea id=\"t\" style=\"position:absolute;left:10px;top:10px;width:380px;height:70px;font:20px sans-serif;padding:2px;border:1px solid #888\"></textarea></div>")]
    [InlineData("<textarea id=\"t\" lang=\"tlh\" style=\"width:300px;height:60px\"></textarea>")]
    public void TheLangOfAFieldOrItsAncestorPicksTheDictionaryAndAMissingOneLeavesWordsUnmarked(string markup)
    {
        Assert.SkipUnless(SpellChecker.IsAvailable && SpellChecker.AvailableLanguages().Any(l => l.StartsWith("en", StringComparison.OrdinalIgnoreCase)), "no English spelling dictionary is installed here");
        using var host = _harness.Start(html: "<body style=\"margin:0;background:#fff\"><style>::spelling-error{background-color:#ff00ff}</style>" + markup + "</body>");
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.False((await s.Call("type", """{"selector":"#t","text":"Thiss is a tset "}""")).IsError);
            System.Text.Json.JsonElement j = default;
            for (var i = 0; i < 60; i++)
            {
                j = (await s.Call("spelling")).Json;
                if (j.GetProperty("state").GetString() == "unavailable")
                {
                    break;
                }

                await Task.Delay(100);
            }

            Assert.True(j.GetProperty("state").GetString() == "unavailable", j.ToString());
            Assert.Equal("tlh", j.GetProperty("language").GetString());
            Assert.Equal(0, j.GetProperty("misspelled").GetArrayLength());
            return 0;
        });
    }

    [Fact]
    public void TheLangOfAFieldChoosesAnInstalledDictionaryOverTheDefaultOne()
    {
        Assert.SkipUnless(SpellChecker.IsAvailable && SpellChecker.AvailableLanguages().Any(l => l.StartsWith("en", StringComparison.OrdinalIgnoreCase)), "no English spelling dictionary is installed here");
        // A small second dictionary in the user's data folder, where the checker looks beside the system's.
        var data = Path.Combine(Path.GetTempPath(), "oneapp-spell-" + Guid.NewGuid().ToString("N")[..8]);
        var folder = Path.Combine(data, "hunspell");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "de_DE.aff"), "SET UTF-8\n");
        File.WriteAllText(Path.Combine(folder, "de_DE.dic"), "3\nHallo\nWelt\nguten\n");
        var before = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", data);
        try
        {
            using var host = _harness.Start(html: "<body style=\"margin:0;font:16px/20px sans-serif;background:#fff\"><style>p{margin:0}</style>"
                + "<input id=\"de\" lang=\"de-DE\" style=\"width:300px\"><div lang=\"de-DE\"><textarea id=\"deep\" style=\"width:300px;height:40px\"></textarea></div>"
                + "<input id=\"en\" style=\"width:300px\"></body>");
            HarnessTests.Drive(host, null, async s =>
            {
                async Task<string[]> Marked(string selector, string text, string expected)
                {
                    Assert.False((await s.Call("type", $$"""{"selector":"{{selector}}","text":"{{text}}"}""")).IsError);
                    for (var i = 0; i < 60; i++)
                    {
                        var words = (await s.Call("spelling", $$"""{"selector":"{{selector}}"}""")).Json.GetProperty("misspelled").EnumerateArray().Select(m => m.GetProperty("word").GetString()!).ToArray();
                        if (words.Contains(expected))
                        {
                            return words;
                        }

                        await Task.Delay(100);
                    }

                    Assert.Fail($"'{expected}' is not marked in {selector}");
                    return [];
                }

                // German words are known to the German dictionary, so only the nonsense is marked; the English field marks them.
                Assert.Equal(["tset"], await Marked("#de", "Hallo Welt tset ", "tset"));
                Assert.Equal(["tset"], await Marked("#deep", "guten Hallo tset ", "tset"));
                Assert.Contains("Hallo", await Marked("#en", "Hallo tset ", "Hallo"));
                Assert.False((await s.Call("capture", CaptureArgs("lang-picks-dictionary.png"))).IsError);
                return 0;
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", before);
            Directory.Delete(data, recursive: true);
        }
    }
}
#endif
