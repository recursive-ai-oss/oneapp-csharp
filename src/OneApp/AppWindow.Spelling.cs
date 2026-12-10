using OneApp.Rendering;
using OneRender.Interaction;

namespace OneApp;

// The window's spell checking: the page's requests are answered from the app's checkers, and the edit menu on a misspelled word offers the fixes.
public sealed partial class AppWindow
{
    /// <summary>The most suggestions the menu shows, as a browser's does.</summary>
    private const int MaxSuggestions = 5;

    private const int SpellSuggestionId = 3000;
    private const int SpellAddId = 3900;
    private const int SpellIgnoreId = 3901;

    private WindowSpelling? _spelling;
    private SpellMenu? _spellMenu;

    /// <summary>The misspelled word an open edit menu offers to fix, and what it offers.</summary>
    private sealed record SpellMenu(Misspelling Word, IReadOnlyList<string> Suggestions);

    private void AttachSpelling()
    {
        if (_host.Spelling.IsOn && !IsPopup)
        {
            _spelling = new WindowSpelling(_host.Spelling, _screen);
            _screen.SpellingHost = _spelling;
        }
    }

    /// <summary>Forgets the marks and checks the page again: the user added or ignored a word.</summary>
    internal void InvalidateSpelling()
    {
        if (_screen.Interactive is { } p && !IsClosed)
        {
            p.InvalidateSpelling();
            DrawPending = true;
        }
    }

    /// <summary>The fields this window's page was told hold misspellings, for the harness to look in.</summary>
    internal IReadOnlyList<RecursiveAI.OneHtml.Node> SpelledFields => _spelling?.CurrentFields() ?? [];

    // The misspelled word an edit menu opened at a point belongs to, with its suggestions, then the menu. Without a word it is the plain edit menu.
    private void OpenEditMenuFor(EditContext context, float x, float y, Misspelling? word)
    {
        if (word is null || context.ReadOnly || _screen.Interactive is not { } page)
        {
            ShowEditContextMenu(context, x, y, null);
            return;
        }

        var shown = false;
        void Show(IReadOnlyList<string> list)
        {
            if (shown || IsClosed)
            {
                return;
            }

            shown = true;
            ShowEditContextMenu(context, x, y, new SpellMenu(word, [.. list.Take(MaxSuggestions)]));
        }

        if (_spelling is { } spelling)
        {
            spelling.SuggestionLanguage = WindowSpelling.LanguageOf(page, word.Element, word.Language);
        }

        try
        {
            if (!page.RequestSuggestions(word, Show))
            {
                Show([]);
            }
        }
        finally
        {
            if (_spelling is { } active)
            {
                active.SuggestionLanguage = null;
            }
        }
    }

    private void RunSpell(int id)
    {
        if (_spellMenu is not { } menu || IsClosed)
        {
            return;
        }

        switch (id)
        {
            case SpellAddId:
            case SpellIgnoreId:
                _ = ChangeWordsAsync(menu.Word, id == SpellAddId);
                break;
            default:
                var index = id - SpellSuggestionId;
                if (index >= 0 && index < menu.Suggestions.Count)
                {
                    ReplaceMisspelled(menu.Word, menu.Suggestions[index]);
                }

                break;
        }
    }

    /// <summary>Replaces a marked word through the editing path: undoable, with <c>insertReplacementText</c>.</summary>
    internal void ReplaceMisspelled(Misspelling word, string replacement)
    {
        if (_screen.Interactive is { } page)
        {
            _screen.Complete(page, p => p.ReplaceMisspelling(word, replacement));
            DrawPending = true;
            _host.NoteAccessibilityChange();
        }
    }

    private async Task ChangeWordsAsync(Misspelling word, bool add)
    {
        var language = _screen.Interactive is { } page ? WindowSpelling.LanguageOf(page, word.Element, word.Language) : word.Language;
        var checker = await _host.Spelling.CheckerFor(language).ConfigureAwait(true);
        if (checker is null)
        {
            return;
        }

        // The checker raises DictionaryChanged, which checks every window's fields again.
        if (add)
        {
            checker.AddWord(word.Word);
        }
        else
        {
            checker.IgnoreWord(word.Word);
        }
    }

    private static string SpellLabel(int id) => id == SpellAddId ? "Add to dictionary" : "Ignore";
}
