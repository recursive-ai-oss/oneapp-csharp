namespace OneApp.Kit;

/// <summary>
/// Splits code into coloured runs, one line at a time. Each language has a small hand-written scanner made from the language's own grammar: it looks at each
/// character a bounded number of times, never throws and never recurses, so the cost is linear in the input and bad input (unterminated strings, a very long
/// line, binary noise) only yields plain or half-coloured runs. Nothing is cached: apps can call it from any thread.
/// </summary>
/// <remarks>
/// A line scanner returns the state the next line starts in (open block comments, multi-line strings and the like), so a caller that edits at the end of a text, such as a
/// stream of generated code, scans again only from the first changed line. State 0 is the state at the start of a text.
/// </remarks>
public static class CodeTokenizer
{
    /// <summary>
    /// Tokenizes a whole text. Lines end at <c>\n</c>; a <c>\r</c> before it is ordinary white space. The result covers every character except the line breaks.
    /// </summary>
    /// <param name="code">The text. Null is empty.</param>
    /// <param name="language">The language; <see cref="CodeLanguage.PlainText"/> gives plain runs.</param>
    /// <returns>The runs in order, with offsets into <paramref name="code"/>.</returns>
    public static CodeToken[] Tokenize(string? code, CodeLanguage language)
    {
        var tokens = new List<CodeToken>();
        if (string.IsNullOrEmpty(code))
        {
            return [];
        }

        int state = 0;
        int pos = 0;
        while (pos <= code.Length)
        {
            int nl = code.IndexOf('\n', pos);
            int end = nl < 0 ? code.Length : nl;
            state = Scan(language, code.AsSpan(pos, end - pos), state, tokens, pos);
            if (nl < 0)
            {
                break;
            }

            pos = nl + 1;
        }

        return tokens.ToArray();
    }

    /// <summary>Tokenizes one line, without its line break.</summary>
    /// <param name="language">The language.</param>
    /// <param name="line">The line's characters.</param>
    /// <param name="state">The state the line starts in: 0 for the first line, else what the previous line returned.</param>
    /// <param name="tokens">Receives the runs in order, with offsets into <paramref name="line"/>; they cover the whole line.</param>
    /// <returns>The state the next line starts in.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tokens"/> is null.</exception>
    public static int TokenizeLine(CodeLanguage language, ReadOnlySpan<char> line, int state, List<CodeToken> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        return Scan(language, line, state, tokens, 0);
    }

    private static int Scan(CodeLanguage language, ReadOnlySpan<char> s, int state, List<CodeToken> list, int origin)
    {
        var o = new Sink(list, origin);
        int next = language switch
        {
            CodeLanguage.CSharp => CSharpLexer.Line(s, state, ref o),
            CodeLanguage.JavaScript => JavaScriptLexer.Line(s, state, ref o, false),
            CodeLanguage.TypeScript => JavaScriptLexer.Line(s, state, ref o, true),
            CodeLanguage.Json => JsonLexer.Line(s, state, ref o),
            CodeLanguage.Html => HtmlLexer.Line(s, state, ref o),
            CodeLanguage.Css => CssLexer.Line(s, state, ref o),
            CodeLanguage.Bash => BashLexer.Line(s, state, ref o),
            CodeLanguage.Python => PythonLexer.Line(s, state, ref o),
            CodeLanguage.Yaml => YamlLexer.Line(s, state, ref o),
            CodeLanguage.Sql => SqlLexer.Line(s, state, ref o),
            CodeLanguage.Markdown => MarkdownLexer.Line(s, state, ref o),
            CodeLanguage.Diff => DiffLexer.Line(s, state, ref o),
            _ => 0,
        };
        o.Finish(s.Length);
        return next < 0 ? 0 : next;
    }
}

/// <summary>Collects runs for one line: fills the gaps with plain runs and joins neighbours of one kind.</summary>
internal struct Sink
{
    private readonly List<CodeToken> _list;
    private readonly int _origin;
    private int _covered;

    /// <summary>Added to every position given to <see cref="Add"/>; set while a nested language scans a slice of the line.</summary>
    public int Shift;

    public Sink(List<CodeToken> list, int origin)
    {
        _list = list;
        _origin = origin;
        _covered = 0;
        Shift = 0;
    }

    public void Add(int start, int end, CodeTokenKind kind)
    {
        start += Shift;
        end += Shift;
        if (start < _covered)
        {
            start = _covered;
        }

        if (end <= start)
        {
            return;
        }

        if (start > _covered)
        {
            Put(_covered, start, CodeTokenKind.Plain);
        }

        Put(start, end, kind);
        _covered = end;
    }

    public void Finish(int length)
    {
        if (length > _covered)
        {
            Put(_covered, length, CodeTokenKind.Plain);
            _covered = length;
        }
    }

    private void Put(int start, int end, CodeTokenKind kind)
    {
        int n = _list.Count;
        if (n > 0)
        {
            CodeToken last = _list[n - 1];
            if (last.Kind == kind && last.End == _origin + start)
            {
                _list[n - 1] = last with { Length = last.Length + (end - start) };
                return;
            }
        }

        _list.Add(new CodeToken(_origin + start, end - start, kind));
    }
}

/// <summary>A fixed set of words looked up by span, so scanners do not allocate a string per identifier.</summary>
internal sealed class WordSet
{
    private readonly string[] _words;
    private readonly StringComparison _cmp;

    public WordSet(string words, bool ignoreCase = false)
    {
        _cmp = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        _words = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Array.Sort(_words, ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    }

    public bool Has(ReadOnlySpan<char> word)
    {
        int lo = 0;
        int hi = _words.Length - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >>> 1;
            int c = word.CompareTo(_words[mid], _cmp);
            if (c == 0)
            {
                return true;
            }

            if (c < 0)
            {
                hi = mid - 1;
            }
            else
            {
                lo = mid + 1;
            }
        }

        return false;
    }
}

/// <summary>Character classes and small scans the language scanners share.</summary>
internal static class Lex
{
    public static char At(ReadOnlySpan<char> s, int i) => (uint)i < (uint)s.Length ? s[i] : '\0';

    public static bool IsIdStart(char c) => char.IsAsciiLetter(c) || c == '_' || c == '$' || (c > 127 && char.IsLetter(c));

    public static bool IsIdPart(char c) => char.IsAsciiLetterOrDigit(c) || c == '_' || c == '$' || (c > 127 && char.IsLetterOrDigit(c));

    public static bool IsSpace(char c) => c is ' ' or '\t' or '\r' or '\f' or '\v';

    public static int SkipSpace(ReadOnlySpan<char> s, int i)
    {
        while (i < s.Length && IsSpace(s[i]))
        {
            i++;
        }

        return i;
    }

    public static int ScanIdent(ReadOnlySpan<char> s, int i)
    {
        while (i < s.Length && IsIdPart(s[i]))
        {
            i++;
        }

        return i;
    }

    public static bool IsPascal(ReadOnlySpan<char> w)
    {
        if (w.Length < 2 || !char.IsAsciiLetterUpper(w[0]))
        {
            return false;
        }

        foreach (char c in w)
        {
            if (char.IsAsciiLetterLower(c))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Scans a number that starts at <paramref name="i"/> (a digit, or a dot before a digit) in the style C-family languages share: radix prefixes, digit separators, a
    /// fraction, an exponent, and trailing letters as suffix. Returns the end.
    /// </summary>
    public static int ScanNumber(ReadOnlySpan<char> s, int i)
    {
        int n = s.Length;
        bool hex = false;
        if (At(s, i) == '0' && At(s, i + 1) is 'x' or 'X')
        {
            hex = true;
        }

        bool dot = false;
        if (At(s, i) == '.')
        {
            dot = true;
            i++;
        }

        while (i < n)
        {
            char c = s[i];
            if (char.IsAsciiLetterOrDigit(c) || c == '_')
            {
                if (!hex && c is 'e' or 'E' && At(s, i + 1) is '+' or '-' && char.IsAsciiDigit(At(s, i + 2)))
                {
                    i += 2;
                    continue;
                }

                i++;
            }
            else if (c == '.' && !dot && !hex && char.IsAsciiDigit(At(s, i + 1)))
            {
                dot = true;
                i++;
            }
            else
            {
                break;
            }
        }

        return i;
    }

    /// <summary>Finds the end of a quoted run that starts after its opening quote, with backslash escapes; returns the index after the closing quote, or -1 at the end of the line.</summary>
    public static int ScanQuoted(ReadOnlySpan<char> s, int i, char quote)
    {
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '\\')
            {
                i += 2;
            }
            else if (c == quote)
            {
                return i + 1;
            }
            else
            {
                i++;
            }
        }

        return -1;
    }
}
