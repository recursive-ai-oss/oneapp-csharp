using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp.Harness;

// Spell checking as a person sees it: which words are marked, and fixing one the way the edit menu does.
internal sealed partial class Verbs
{
    private Verb SpellingVerb => new("spelling",
        "Lists the misspelled words the window marks now, and fixes one. Returns {state, language, reason, misspelled:[{word, element, x, y, width, height}]}: the spell checker's state (off, waiting, active, unavailable, with the reason when it cannot work), and each marked word with its element and box in CSS pixels, "
        + "so 'click' with button 'right' at its x and y opens the edit menu on it (suggestions first, then Add to dictionary and Ignore; choose a row with 'edit_menu'). 'word' limits the list to that word. "
        + "'replace' (with 'word') puts that text in place of the first marked 'word' through the editing path, as a menu suggestion does: undoable, one step. Marks arrive a moment after typing; wait or call again.",
        Schema(Props(
            SelectorProp,
            Prop("word", "string", "Only this word."),
            Prop("replace", "string", "Replace the first marked 'word' with this text."))), true,
        a =>
        {
            var only = a.String("selector");
            var word = a.String("word");
            var replace = a.String("replace");
            if (replace is not null && word is null)
            {
                throw HarnessException.Invalid("'replace': name the marked word to replace in 'word'.");
            }

            var found = Marked(only, word);
            if (replace is not null)
            {
                var hit = found.FirstOrDefault() ?? throw new HarnessException("no_match", $"No marked word '{word}'. Type it into a spell-checked field and wait for the mark.");
                W.ReplaceMisspelled(hit.Mark, replace);
                Settle();
                found = Marked(only, word);
            }

            var status = _host.SpellcheckStatus;
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteString("state", status.State.ToString().ToLowerInvariant());
            w.WriteString("language", status.Language);
            w.WriteString("reason", status.Reason);
            w.WriteStartArray("misspelled");
            foreach (var m in found)
            {
                w.WriteStartObject();
                w.WriteString("word", m.Mark.Word);
                w.WriteString("element", Describe(m.Mark.Element));
                w.WriteNumber("x", Math.Round(m.X, 1));
                w.WriteNumber("y", Math.Round(m.Y, 1));
                w.WriteNumber("width", Math.Round(m.Mark.Bounds.Width, 1));
                w.WriteNumber("height", Math.Round(m.Mark.Bounds.Height, 1));
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private sealed record MarkedWord(Misspelling Mark, double X, double Y);

    // The marks are found as a pointer finds them: probing the boxes of the fields the page was told about, and the focused one.
    private List<MarkedWord> Marked(string? selector, string? word)
    {
        var fields = new List<Node>();
        if (selector is not null)
        {
            fields.Add(Find(selector, 0, out _));
        }
        else
        {
            fields.AddRange(W.SpelledFields);
            if (!Page.FocusedElement.IsNull && !fields.Contains(Page.FocusedElement))
            {
                fields.Add(Page.FocusedElement);
            }
        }

        var result = new List<MarkedWord>();
        foreach (var field in fields)
        {
            if (BoxOf(field) is not { } box)
            {
                continue;
            }

            for (var y = box.Y + 2; y < box.Y + box.Height && result.Count < 500; y += 4)
            {
                for (var x = box.X + 1; x < box.X + box.Width; x += 2)
                {
                    if (W.Screen.MisspellingAt(x, y) is { } m && (word is null || m.Word == word)
                        && !result.Exists(r => r.Mark.Bounds.X == m.Bounds.X && r.Mark.Bounds.Y == m.Bounds.Y && r.Mark.Word == m.Word))
                    {
                        result.Add(new MarkedWord(m, m.Bounds.X + (m.Bounds.Width / 2), m.Bounds.Y + (m.Bounds.Height / 2)));
                    }
                }
            }
        }

        return result;
    }
}
