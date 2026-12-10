using OnePlatform;
using OnePlatform.Spelling;
using OneRender.Interaction;
using Xunit;

namespace OneApp.Tests;

/// <summary>
/// Spell checking in an app window on the headless backend: a typed misspelling is marked, the edit menu on it offers suggestions at the top, and a
/// suggestion replaces the word as one undo step. Needs an installed dictionary for English (Hunspell on Linux); without one the tests skip.
/// </summary>
public sealed class SpellingTests
{
    private const string Page = "<body style='margin:0;background:#fff;font:16px/20px sans-serif;color:#000'>"
        + "<input id='field' style='position:absolute;left:10px;top:10px;width:300px'>"
        + "<input id='quiet' spellcheck='false' value='Thiss tset' style='position:absolute;left:10px;top:50px;width:300px'>"
        + "</body>";

    private static bool HasEnglish()
    {
        try
        {
            return SpellChecker.IsAvailable && SpellChecker.AvailableLanguages().Any(l => l.StartsWith("en", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is SpellingUnavailableException or PlatformException)
        {
            return false;
        }
    }

    private static AppHost Open(SpellcheckSetting setting = default)
    {
        Assert.SkipUnless(HasEnglish(), "no English spelling dictionary is installed here");
        var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 340, Height = 100, Spellcheck = setting });
        host.Step(0);
        return host;
    }

    private static void Pump(AppHost host, Func<bool> done, string what)
    {
        var end = DateTime.UtcNow.AddSeconds(15);
        while (!done() && DateTime.UtcNow < end)
        {
            host.Step(10);
        }

        Assert.True(done(), what);
    }

    private static (float X, float Y) Centre(AppHost host, string id, float dx)
    {
        var b = host.BoundsOf(id)!.Value;
        return (b.X + dx, b.Y + (b.H / 2));
    }

    private static void Click(AppHost host, float x, float y, MouseButton button = MouseButton.Left)
    {
        var input = host.Platform.Injector;
        var id = host.Window.Id;
        input.PointerMove(id, x, y);
        host.Step(0);
        input.PointerButton(id, button, true);
        input.PointerButton(id, button, false);
        host.Step(0);
        host.Step(0);
    }

    private static void Type(AppHost host, string text)
    {
        host.Platform.Injector.Text(host.Window.Id, text);
        host.Step(0);
        host.Step(0);
    }

    private static string Value(AppHost host, string id) => host.Page!.GetValue(host.Page.FindElement(id));

    // Finds the marked word by pointing along the field, as a person would hover it.
    private static (float X, float Y)? Find(AppHost host, string id, string word)
    {
        var b = host.BoundsOf(id)!.Value;
        for (var x = b.X + 4; x < b.X + b.W; x += 2)
        {
            if (host.MainWindow.Screen.MisspellingAt(x, b.Y + (b.H / 2)) is { } m && m.Word == word)
            {
                return (x, b.Y + (b.H / 2));
            }
        }

        return null;
    }

    private static void TypeMisspelled(AppHost host)
    {
        var (x, y) = Centre(host, "field", 20);
        Click(host, x, y);
        Type(host, "Thiss is a tset ");
        Pump(host, () => Find(host, "field", "tset") is not null && Find(host, "field", "Thiss") is not null, "the misspelled words were not marked");
    }

    [Fact]
    public void ATypedMisspellingIsMarkedAndAGoodWordIsNot()
    {
        using var host = Open();
        TypeMisspelled(host);
        Assert.Null(Find(host, "field", "is"));
        Assert.Equal(SpellcheckState.Active, host.SpellcheckStatus.State);
    }

    [Fact]
    public void SpellcheckFalseAndSpellcheckOffLeaveWordsUnmarked()
    {
        using (var host = Open())
        {
            var (x, y) = Centre(host, "quiet", 20);
            Click(host, x, y);
            for (var i = 0; i < 40; i++)
            {
                host.Step(10);
            }

            Assert.Null(Find(host, "quiet", "tset"));
        }

        using var off = Open(SpellcheckSetting.Off);
        Assert.Equal(SpellcheckState.Off, off.SpellcheckStatus.State);
        var (ox, oy) = Centre(off, "field", 20);
        Click(off, ox, oy);
        Type(off, "Thiss tset ");
        for (var i = 0; i < 40; i++)
        {
            off.Step(10);
        }

        Assert.Null(Find(off, "field", "tset"));
    }

    [Fact]
    public void ARightClickOnAMisspelledWordSelectsItAndTheMenuOffersSuggestionsFirst()
    {
        using var host = Open();
        TypeMisspelled(host);
        var (x, y) = Find(host, "field", "tset")!.Value;
        Click(host, x, y, MouseButton.Right);
        Pump(host, () => host.MainWindow.OpenEditMenu() is not null, "no menu opened");
        var rows = host.MainWindow.OpenEditMenu()!.Rows.Select(r => r.Label).ToArray();
        Assert.Equal("tset", host.Page!.GetSelectedText());
        var add = Array.IndexOf(rows, "Add to dictionary");
        Assert.True(add >= 1, "suggestions come before Add to dictionary: " + string.Join("|", rows));
        Assert.Equal("Ignore", rows[add + 1]);
        Assert.Contains("Undo", rows);
        Assert.Contains("test", rows.Take(add));
    }

    [Fact]
    public void ChoosingASuggestionReplacesTheWordAndUndoBringsItBack()
    {
        using var host = Open();
        TypeMisspelled(host);
        var (x, y) = Find(host, "field", "tset")!.Value;
        Click(host, x, y, MouseButton.Right);
        Pump(host, () => host.MainWindow.OpenEditMenu() is not null, "no menu opened");
        var menu = host.MainWindow.OpenEditMenu()!;
        Assert.True(host.MainWindow.ChooseEditMenuRow(menu, menu.Rows.First(r => r.Label == "test")));
        Pump(host, () => Value(host, "field") == "Thiss is a test ", "the suggestion did not replace the word, value: " + Value(host, "field"));

        var input = host.Platform.Injector;
        input.Key(host.Window.Id, Key.LeftControl, true);
        input.KeyPress(host.Window.Id, Key.Z);
        input.Key(host.Window.Id, Key.LeftControl, false);
        host.Step(0);
        host.Step(0);
        Assert.Equal("Thiss is a tset ", Value(host, "field"));
    }

    [Fact]
    public void TheMenuKeyOnAMisspelledWordOffersTheSameSuggestions()
    {
        using var host = Open();
        TypeMisspelled(host);
        // Put the caret inside the second word with the keyboard, then ask for the menu.
        var input = host.Platform.Injector;
        var id = host.Window.Id;
        input.KeyPress(id, Key.Home);
        for (var i = 0; i < 3; i++)
        {
            input.KeyPress(id, Key.ArrowRight);
        }

        host.Step(0);
        Pump(host, () => Find(host, "field", "Thiss") is not null, "marks went away");
        input.KeyPress(id, Key.Menu);
        Pump(host, () => host.MainWindow.OpenEditMenu() is not null, "no menu opened");
        Assert.Contains("Add to dictionary", host.MainWindow.OpenEditMenu()!.Rows.Select(r => r.Label));
    }

    [Fact]
    public void ALanguageWithNoDictionaryIsReportedAndLeavesWordsUnmarked()
    {
        using var host = Open(SpellcheckSetting.ForLanguage("tlh-KL"));
        var (x, y) = Centre(host, "field", 20);
        Click(host, x, y);
        Type(host, "Thiss tset ");
        Pump(host, () => host.SpellcheckStatus.State == SpellcheckState.Unavailable, "no typed reason");
        Assert.NotEmpty(host.SpellcheckStatus.Reason);
        Assert.Null(Find(host, "field", "tset"));
    }

    private static AppHost OpenPage(string page, int height = 140)
    {
        Assert.SkipUnless(HasEnglish(), "no English spelling dictionary is installed here");
        var host = AppHost.Create(new AppOptions(page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 340, Height = height, });
        host.Step(0);
        return host;
    }

    private const string LangPage = "<body style='margin:0;background:#fff;font:16px/20px sans-serif;color:#000'>"
        + "<input id='own' lang='tlh' style='position:absolute;left:10px;top:10px;width:300px'>"
        + "<div lang='tlh'><textarea id='inherited' style='position:absolute;left:10px;top:50px;width:300px;height:40px'></textarea></div>"
        + "</body>";

    [Fact]
    public void TheLangAttributeOfAFieldChoosesTheDictionaryAndAnUnknownOneLeavesWordsUnmarked()
    {
        using var host = OpenPage(LangPage);
        var (x, y) = Centre(host, "own", 20);
        Click(host, x, y);
        Type(host, "Thiss is a tset ");
        Pump(host, () => host.SpellcheckStatus.State == SpellcheckState.Unavailable, "tlh was not asked for");
        Assert.Equal("tlh", host.SpellcheckStatus.Language);
        Assert.Null(Find(host, "own", "tset"));
    }

    [Fact]
    public void TheLangAttributeOfAnAncestorChoosesTheDictionary()
    {
        using var host = OpenPage(LangPage);
        var (x, y) = Centre(host, "inherited", 20);
        Click(host, x, y);
        Type(host, "Thiss is a tset ");
        Pump(host, () => host.SpellcheckStatus.State == SpellcheckState.Unavailable, "tlh was not asked for");
        Assert.Equal("tlh", host.SpellcheckStatus.Language);
        Assert.Null(Find(host, "inherited", "tset"));
    }

    [Fact]
    public void TypingInAContenteditableKeepsTheMarksOfAnotherField()
    {
        using var host = OpenPage("<body style='margin:0;background:#fff;font:16px/20px sans-serif;color:#000'>"
            + "<input id='field' style='position:absolute;left:10px;top:10px;width:300px'>"
            + "<div id='edit' contenteditable='true' style='position:absolute;left:10px;top:50px;width:300px;height:30px'></div></body>");
        var (fx, fy) = Centre(host, "field", 20);
        Click(host, fx, fy);
        Type(host, "Thiss tset ");
        Pump(host, () => Find(host, "field", "tset") is not null, "the input was not marked");
        var (x, y) = Centre(host, "edit", 20);
        Click(host, x, y);
        Type(host, "Hello wrold ");
        Pump(host, () => Find(host, "edit", "wrold") is not null, "the editable was not marked");
        Assert.NotNull(Find(host, "field", "tset"));
        Assert.NotNull(Find(host, "field", "Thiss"));
    }
}
