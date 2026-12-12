using OneUI.Components;

namespace OneApp.Kit;

internal sealed class CodeLine
{
    public int Key { get; init; }
    public int Number { get; init; }
    public string Text { get; init; } = "";

    /// <summary>Null when the whole line is in the text colour.</summary>
    public CodeSegment[]? Segments { get; init; }
}

internal sealed class CodeSegment
{
    public int Key { get; init; }
    public string Text { get; init; } = "";

    /// <summary>The kind's lower-case name, used as <c>data-t</c>; empty for the text colour.</summary>
    public string Kind { get; init; } = "";
}

/// <summary>
/// A block of code in a monospaced face on the muted surface, with an optional title bar and a copy button. When <see cref="Language"/> names a language
/// <see cref="CodeTokenizer"/> knows, the code is coloured from the <c>--code-*</c> tokens (comments, keywords, strings, numbers, types, functions and so on, with light and
/// dark values in <see cref="Theme"/>); any other language shows plain text. The colours do not change the text: copying, selecting and screen readers see the code as given.
/// Long lines scroll sideways, or wrap with <see cref="Wrap"/>.
/// </summary>
/// <remarks>
/// The copy button calls <see cref="OnCopy"/> with the whole text; the kit does not touch the clipboard itself, so the app puts the text where it wants it (OneApp's
/// clipboard, or <c>navigator.clipboard</c> in the browser). The button says "Copied" until it loses focus.
/// Changing <see cref="Code"/> scans again from the first changed line only, so text that grows at its end (a streamed reply) costs the new lines, not the whole block.
/// Punctuation and operators are drawn in the text colour. To restyle a kind, override its token (<c>--code-keyword</c> and so on) on the block or an ancestor. All members are for the UI thread.
/// </remarks>
public partial class CodeBlock
{
    /// <summary>The code to show. Line breaks are kept.</summary>
    [Param]
    public partial string Code { get; set; }

    /// <summary>A title for the header, usually a file name; null or empty for no header.</summary>
    [Param]
    public partial string? Title { get; set; }

    /// <summary>
    /// The language, set as <c>data-language</c> and used to colour the code: a name or file extension <see cref="CodeLanguages.Parse"/> knows (<c>csharp</c>, <c>ts</c>, <c>json</c>,
    /// <c>html</c>, <c>css</c>, <c>bash</c>, <c>python</c>, <c>yaml</c>, <c>sql</c>, <c>markdown</c>, <c>diff</c> and their usual aliases). Anything else, or null, is plain text.
    /// </summary>
    [Param]
    public partial string? Language { get; set; }

    /// <summary>Whether to colour the code when the language is known. Default true.</summary>
    [Param]
    public partial bool Highlight { get; set; }

    /// <summary>Whether line numbers are drawn. Default false.</summary>
    [Param]
    public partial bool LineNumbers { get; set; }

    /// <summary>Whether long lines wrap instead of scrolling. Default false.</summary>
    [Param]
    public partial bool Wrap { get; set; }

    /// <summary>Whether to use the compact size (12 px padding becomes 8 px). Default false.</summary>
    [Param]
    public partial bool Small { get; set; }

    /// <summary>Whether the copy button is shown. Default true.</summary>
    [Param]
    public partial bool CanCopy { get; set; }

    /// <summary>Called with the whole text when the copy button is pressed.</summary>
    [Param]
    public partial Action<string>? OnCopy { get; set; }

    [State]
    private partial bool Copied { get; set; }

    /// <summary>Creates an empty block with a copy button.</summary>
    public CodeBlock()
    {
        Code = "";
        CanCopy = true;
        Highlight = true;
    }

    private bool HasHeader => !string.IsNullOrEmpty(Title);

    // The lines built for the last text and language. A change keeps the lines before the first changed one and scans from there; _endStates[i] is the
    // scanner state after line i, so a scan can resume mid-text.
    private readonly List<CodeLine> _lines = new();
    private readonly List<int> _endStates = new();
    private readonly List<CodeToken> _scratch = new();
    private string _text = "";
    private CodeLanguage _language;
    private IReadOnlyList<CodeLine>? _shown;

    /// <summary>How many lines have been built from text so far; tests use it to check that a change scans only from the first changed line.</summary>
    internal int LinesBuilt { get; private set; }

    private IReadOnlyList<CodeLine> Lines
    {
        get
        {
            string code = Code ?? "";
            if (code.Contains('\r', StringComparison.Ordinal))
            {
                code = code.Replace("\r\n", "\n", StringComparison.Ordinal);
            }

            CodeLanguage language = Highlight ? CodeLanguages.Parse(Language) : CodeLanguage.PlainText;
            if (_shown is not null && language == _language && string.Equals(code, _text, StringComparison.Ordinal))
            {
                return _shown;
            }

            int keep = 0;
            if (_shown is not null && language == _language)
            {
                int common = _text.AsSpan().CommonPrefixLength(code.AsSpan());
                keep = Math.Min(code.AsSpan(0, common).Count('\n'), _lines.Count);
            }

            _lines.RemoveRange(keep, _lines.Count - keep);
            _endStates.RemoveRange(keep, _endStates.Count - keep);
            int pos = 0;
            for (int skipped = 0; skipped < keep; skipped++)
            {
                pos = code.IndexOf('\n', pos) + 1;
            }

            int state = keep > 0 ? _endStates[keep - 1] : 0;
            int index = keep;
            while (pos <= code.Length)
            {
                int nl = code.IndexOf('\n', pos);
                int end = nl < 0 ? code.Length : nl;
                if (nl < 0 && end == pos && index > 0)
                {
                    // A trailing line break does not start another line.
                    break;
                }

                _lines.Add(MakeLine(code, pos, end, index, language, ref state));
                _endStates.Add(state);
                index++;
                if (nl < 0)
                {
                    break;
                }

                pos = nl + 1;
            }

            _text = code;
            _language = language;
            _shown = _lines.ToArray();
            return _shown;
        }
    }

    private CodeLine MakeLine(string code, int start, int end, int index, CodeLanguage language, ref int state)
    {
        LinesBuilt++;
        string text = code.Substring(start, end - start);
        if (language == CodeLanguage.PlainText || text.Length == 0)
        {
            if (language != CodeLanguage.PlainText)
            {
                // Still carry the state through an empty line (a block comment or string may be open).
                _scratch.Clear();
                state = CodeTokenizer.TokenizeLine(language, text, state, _scratch);
            }

            return new CodeLine { Key = index, Number = index + 1, Text = text };
        }

        _scratch.Clear();
        state = CodeTokenizer.TokenizeLine(language, text, state, _scratch);
        var segments = new List<CodeSegment>(_scratch.Count);
        string kind = "";
        int segStart = 0;
        int segEnd = 0;
        foreach (CodeToken token in _scratch)
        {
            string k = KindName(token.Kind);
            if (segEnd > segStart && k != kind)
            {
                segments.Add(new CodeSegment { Key = segments.Count, Text = text.Substring(segStart, segEnd - segStart), Kind = kind });
                segStart = segEnd;
            }

            kind = k;
            segEnd = token.End;
        }

        if (segEnd > segStart)
        {
            segments.Add(new CodeSegment { Key = segments.Count, Text = text.Substring(segStart, segEnd - segStart), Kind = kind });
        }

        bool plain = segments.Count == 0 || (segments.Count == 1 && segments[0].Kind.Length == 0);
        return new CodeLine { Key = index, Number = index + 1, Text = text, Segments = plain ? null : segments.ToArray() };
    }

    // Punctuation and operators use the text colour, so they join the plain runs around them instead of becoming elements of their own.
    private static string KindName(CodeTokenKind kind) => kind switch
    {
        CodeTokenKind.Plain or CodeTokenKind.Punctuation or CodeTokenKind.Operator => "",
        CodeTokenKind.Comment => "comment",
        CodeTokenKind.Keyword => "keyword",
        CodeTokenKind.StringLiteral => "string",
        CodeTokenKind.Number => "number",
        CodeTokenKind.Constant => "constant",
        CodeTokenKind.Type => "type",
        CodeTokenKind.Function => "function",
        CodeTokenKind.Property => "property",
        CodeTokenKind.Tag => "tag",
        CodeTokenKind.Attribute => "attribute",
        CodeTokenKind.Variable => "variable",
        CodeTokenKind.Meta => "meta",
        CodeTokenKind.Heading => "heading",
        CodeTokenKind.Added => "added",
        _ => "removed",
    };

    private void Copy()
    {
        OnCopy?.Invoke(Code ?? "");
        Copied = true;
    }

    private void CopyBlurred() => Copied = false;
}
