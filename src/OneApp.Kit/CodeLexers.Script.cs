namespace OneApp.Kit;

/// <summary>Bash (the Bash reference manual). State: 0 normal, 1 inside a double-quoted string, 2 inside a single-quoted string.</summary>
internal static class BashLexer
{
    private static readonly WordSet Keywords = new("if then else elif fi for while until do done case esac in function select time coproc");

    // Keywords after which a command starts.
    private static readonly WordSet CommandAfter = new("if then else elif while until do time");

    public static int Line(ReadOnlySpan<char> s, int state, ref Sink o)
    {
        int n = s.Length;
        int i = 0;
        if (state == 1)
        {
            i = DoubleQuoted(s, 0, ref o);
            if (i < 0)
            {
                return 1;
            }
        }
        else if (state == 2)
        {
            int e = s.IndexOf('\'');
            if (e < 0)
            {
                o.Add(0, n, CodeTokenKind.StringLiteral);
                return 2;
            }

            o.Add(0, e + 1, CodeTokenKind.StringLiteral);
            i = e + 1;
        }

        bool cmd = true;
        bool value = false;
        // A leading "$ " is a prompt.
        int first = Lex.SkipSpace(s, i);
        if (i == 0 && Lex.At(s, first) == '$' && Lex.IsSpace(Lex.At(s, first + 1)))
        {
            o.Add(first, first + 1, CodeTokenKind.Meta);
            i = first + 1;
        }

        while (i < n)
        {
            char c = s[i];
            bool wordStart = i == 0 || Lex.IsSpace(s[i - 1]) || s[i - 1] is ';' or '|' or '&' or '(' or '{';
            if (value && c is '"' or '\'' or '$' or ';' or '|' or '&' or '(' or '`' or '<' or '>' or '\\' || Lex.IsSpace(c))
            {
                value = false;
            }

            if (Lex.IsSpace(c))
            {
                i++;
            }
            else if (c == '#' && wordStart)
            {
                o.Add(i, n, CodeTokenKind.Comment);
                return 0;
            }
            else if (c == '"')
            {
                int e = DoubleQuoted(s, i + 1, ref o, i);
                if (e < 0)
                {
                    return 1;
                }

                i = e;
                cmd = false;
            }
            else if (c == '\'')
            {
                int e = i + 1 < n ? s[(i + 1)..].IndexOf('\'') : -1;
                if (e < 0)
                {
                    o.Add(i, n, CodeTokenKind.StringLiteral);
                    return 2;
                }

                o.Add(i, i + 1 + e + 1, CodeTokenKind.StringLiteral);
                i += e + 2;
                cmd = false;
            }
            else if (c == '$')
            {
                int e = Dollar(s, i);
                o.Add(i, e, e > i + 1 ? CodeTokenKind.Variable : CodeTokenKind.Operator);
                i = e;
            }
            else if (c == '\\')
            {
                i += 2;
            }
            else if (c is ';' or '|' or '&' or '(' or '{' or '`')
            {
                o.Add(i, i + 1, CodeTokenKind.Operator);
                cmd = true;
                i++;
            }
            else if (c is ')' or '}' or '<' or '>' or '=' or '!' or '[' or ']')
            {
                o.Add(i, i + 1, CodeTokenKind.Operator);
                if (c == '!')
                {
                    cmd = true;
                }
                else if (c == '[')
                {
                    cmd = false;
                }
                else if (c == '=')
                {
                    value = true;
                }

                i++;
            }
            else if (c == '-' && wordStart && (char.IsAsciiLetter(Lex.At(s, i + 1)) || Lex.At(s, i + 1) == '-'))
            {
                int e = i + 1;
                while (e < n && (char.IsAsciiLetterOrDigit(s[e]) || s[e] is '-' or '_'))
                {
                    e++;
                }

                o.Add(i, e, CodeTokenKind.Attribute);
                cmd = false;
                i = e;
            }
            else
            {
                int e = i;
                while (e < n && !Lex.IsSpace(s[e]) && s[e] is not (';' or '|' or '&' or '<' or '>' or '(' or ')' or '"' or '\'' or '$' or '`' or '=' or '\\' or '#' or '{' or '}'))
                {
                    e++;
                }

                if (e == i)
                {
                    // '#' in the middle of a word.
                    i++;
                    continue;
                }

                ReadOnlySpan<char> w = s.Slice(i, e - i);
                if (value)
                {
                    // The word after '=' is the assigned value, not a command.
                    value = false;
                }
                else if (Lex.At(s, e) == '=' && wordStart && IsName(w))
                {
                    o.Add(i, e, CodeTokenKind.Variable);
                }
                else if (Keywords.Has(w) && (cmd || w is "in" or "do" or "then" or "done" or "fi" or "esac" or "else"))
                {
                    o.Add(i, e, CodeTokenKind.Keyword);
                    cmd = CommandAfter.Has(w);
                }
                else if (cmd)
                {
                    o.Add(i, e, CodeTokenKind.Function);
                    cmd = false;
                }
                else if (IsNumber(w))
                {
                    o.Add(i, e, CodeTokenKind.Number);
                }

                i = e;
            }
        }

        return 0;
    }

    private static bool IsName(ReadOnlySpan<char> w)
    {
        if (w.Length == 0 || !(char.IsAsciiLetter(w[0]) || w[0] == '_'))
        {
            return false;
        }

        foreach (char c in w)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsNumber(ReadOnlySpan<char> w)
    {
        foreach (char c in w)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return w.Length > 0;
    }

    // Returns the index after a variable reference that starts with '$' at i: $name, ${...}, $( (the paren is left), $1, $?.
    private static int Dollar(ReadOnlySpan<char> s, int i)
    {
        char c = Lex.At(s, i + 1);
        if (c == '{')
        {
            int e = s[(i + 2)..].IndexOf('}');
            return e < 0 ? s.Length : i + 2 + e + 1;
        }

        if (c == '(')
        {
            return i + 1;
        }

        if (char.IsAsciiLetter(c) || c == '_')
        {
            int e = i + 2;
            while (e < s.Length && (char.IsAsciiLetterOrDigit(s[e]) || s[e] == '_'))
            {
                e++;
            }

            return e;
        }

        if (char.IsAsciiDigit(c) || c is '?' or '#' or '@' or '*' or '!' or '$' or '-')
        {
            return i + 2;
        }

        return i + 1;
    }

    // Colours the inside of a double-quoted string from `from`: text as String, $references as Variable. Returns the index after the closing quote or -1 if the line ends first.
    private static int DoubleQuoted(ReadOnlySpan<char> s, int from, ref Sink o, int paintFrom = -1)
    {
        int n = s.Length;
        int i = from;
        int start = paintFrom >= 0 ? paintFrom : from;
        while (i < n)
        {
            char c = s[i];
            if (c == '\\')
            {
                i += 2;
            }
            else if (c == '"')
            {
                o.Add(start, i + 1, CodeTokenKind.StringLiteral);
                return i + 1;
            }
            else if (c == '$')
            {
                int e = Dollar(s, i);
                if (e > i + 1 && Lex.At(s, i + 1) != '(')
                {
                    o.Add(start, i, CodeTokenKind.StringLiteral);
                    o.Add(i, e, CodeTokenKind.Variable);
                    start = e;
                    i = e;
                }
                else
                {
                    i = e;
                }
            }
            else
            {
                i++;
            }
        }

        o.Add(start, n, CodeTokenKind.StringLiteral);
        return -1;
    }
}

/// <summary>Python (the language reference's lexical analysis). State: 0 normal; 1 inside a <c>'''</c> string, 2 inside a <c>"""</c> string; add 4 when the string is raw.</summary>
internal static class PythonLexer
{
    private static readonly WordSet Keywords = new(
        "and as assert async await break class continue def del elif else except finally for from global if import in is lambda nonlocal not or pass raise return try while with yield match case");

    private static readonly WordSet Constants = new("True False None Ellipsis NotImplemented __debug__");

    private static readonly WordSet Types = new(
        "bool bytearray bytes complex dict float frozenset int list object set slice str tuple type range memoryview property super Exception BaseException ValueError TypeError KeyError IndexError RuntimeError");

    public static int Line(ReadOnlySpan<char> s, int state, ref Sink o)
    {
        int n = s.Length;
        int i = 0;
        if ((state & 3) != 0)
        {
            char q = (state & 3) == 1 ? '\'' : '"';
            int e = TripleEnd(s, 0, q);
            if (e < 0)
            {
                o.Add(0, n, CodeTokenKind.StringLiteral);
                return state;
            }

            o.Add(0, e, CodeTokenKind.StringLiteral);
            i = e;
        }

        bool lineStart = true;
        string? pendingName = null;
        while (i < n)
        {
            char c = s[i];
            if (Lex.IsSpace(c))
            {
                i++;
                continue;
            }

            bool first = lineStart;
            lineStart = false;
            if (c == '#')
            {
                o.Add(i, n, CodeTokenKind.Comment);
                return 0;
            }

            if (c is '"' or '\'' || (Lex.IsIdStart(c) && PrefixedQuote(s, i)))
            {
                int p = i;
                bool raw = false;
                while (p < n && s[p] is not ('"' or '\''))
                {
                    raw |= s[p] is 'r' or 'R';
                    p++;
                }

                char q = s[p];
                bool triple = Lex.At(s, p + 1) == q && Lex.At(s, p + 2) == q;
                if (triple)
                {
                    int e = TripleEnd(s, p + 3, q);
                    if (e < 0)
                    {
                        o.Add(i, n, CodeTokenKind.StringLiteral);
                        return (q == '\'' ? 1 : 2) | (raw ? 4 : 0);
                    }

                    o.Add(i, e, CodeTokenKind.StringLiteral);
                    i = e;
                }
                else
                {
                    int e = Lex.ScanQuoted(s, p + 1, q);
                    int end = e < 0 ? n : e;
                    o.Add(i, end, CodeTokenKind.StringLiteral);
                    i = end;
                }

                continue;
            }

            if (c == '@' && first)
            {
                int e = i + 1;
                while (e < n && (Lex.IsIdPart(s[e]) || s[e] == '.'))
                {
                    e++;
                }

                o.Add(i, e, CodeTokenKind.Meta);
                i = e;
                continue;
            }

            if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(Lex.At(s, i + 1))))
            {
                int e = Lex.ScanNumber(s, i);
                o.Add(i, e, CodeTokenKind.Number);
                i = e;
                continue;
            }

            if (Lex.IsIdStart(c))
            {
                int e = Lex.ScanIdent(s, i);
                ReadOnlySpan<char> w = s.Slice(i, e - i);
                CodeTokenKind kind = CodeTokenKind.Plain;
                if (pendingName is not null)
                {
                    kind = pendingName == "def" ? CodeTokenKind.Function : CodeTokenKind.Type;
                    pendingName = null;
                }
                else if (Constants.Has(w))
                {
                    kind = CodeTokenKind.Constant;
                }
                else if (Keywords.Has(w) && !(w is "match" or "case" && !first))
                {
                    kind = CodeTokenKind.Keyword;
                    if (w is "def" or "class")
                    {
                        pendingName = w.ToString();
                    }
                }
                else if (Types.Has(w))
                {
                    kind = CodeTokenKind.Type;
                }
                else if (Lex.At(s, Lex.SkipSpace(s, e)) == '(')
                {
                    kind = CodeTokenKind.Function;
                }
                else if (Lex.IsPascal(w))
                {
                    kind = CodeTokenKind.Type;
                }
                else if (w is "self" or "cls")
                {
                    kind = CodeTokenKind.Variable;
                }

                o.Add(i, e, kind);
                i = e;
                continue;
            }

            o.Add(i, i + 1, c is '(' or ')' or '[' or ']' or '{' or '}' or ',' or ':' or '.' or ';' ? CodeTokenKind.Punctuation : CodeTokenKind.Operator);
            i++;
        }

        return 0;
    }

    // True when the identifier at i is a string prefix (r, b, u, f, rb, br, fr, rf in any case) directly followed by a quote.
    private static bool PrefixedQuote(ReadOnlySpan<char> s, int i)
    {
        int p = i;
        while (p < s.Length && p - i < 3 && s[p] is 'r' or 'R' or 'b' or 'B' or 'u' or 'U' or 'f' or 'F')
        {
            p++;
        }

        return p > i && p - i <= 2 && Lex.At(s, p) is '"' or '\'';
    }

    private static int TripleEnd(ReadOnlySpan<char> s, int from, char q)
    {
        int i = from;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '\\')
            {
                i += 2;
            }
            else if (c == q && Lex.At(s, i + 1) == q && Lex.At(s, i + 2) == q)
            {
                return i + 3;
            }
            else
            {
                i++;
            }
        }

        return -1;
    }
}

/// <summary>Unified diffs. No state.</summary>
internal static class DiffLexer
{
    public static int Line(ReadOnlySpan<char> s, int state, ref Sink o)
    {
        _ = state;
        if (s.Length == 0)
        {
            return 0;
        }

        CodeTokenKind kind = s[0] switch
        {
            '+' when s.StartsWith("+++ ") || s.StartsWith("+++\t") => CodeTokenKind.Meta,
            '-' when s.StartsWith("--- ") || s.StartsWith("---\t") => CodeTokenKind.Meta,
            '+' => CodeTokenKind.Added,
            '-' => CodeTokenKind.Removed,
            '@' when s.StartsWith("@@") => CodeTokenKind.Heading,
            '\\' => CodeTokenKind.Comment,
            'd' when s.StartsWith("diff ") => CodeTokenKind.Meta,
            'i' when s.StartsWith("index ") => CodeTokenKind.Meta,
            'n' when s.StartsWith("new file") || s.StartsWith("new mode") => CodeTokenKind.Meta,
            'o' when s.StartsWith("old mode") => CodeTokenKind.Meta,
            'd' when s.StartsWith("deleted file") => CodeTokenKind.Meta,
            's' when s.StartsWith("similarity index") => CodeTokenKind.Meta,
            'r' when s.StartsWith("rename ") => CodeTokenKind.Meta,
            'B' when s.StartsWith("Binary files") => CodeTokenKind.Meta,
            _ => CodeTokenKind.Plain,
        };
        if (kind == CodeTokenKind.Heading)
        {
            // "@@ -1,3 +1,4 @@ context": the ranges are the heading, the context after is plain.
            int e = s[2..].IndexOf("@@");
            o.Add(0, e < 0 ? s.Length : e + 4, CodeTokenKind.Heading);
        }
        else if (kind != CodeTokenKind.Plain)
        {
            o.Add(0, s.Length, kind);
        }

        return 0;
    }
}

/// <summary>Markdown (CommonMark's block and inline syntax, coloured line by line). State: 0 normal; otherwise inside a code fence: bit 0 set, bit 1 the fence character (1 for a tilde), the bits above its length.</summary>
internal static class MarkdownLexer
{
    public static int Line(ReadOnlySpan<char> s, int state, ref Sink o)
    {
        int n = s.Length;
        int indent = 0;
        while (indent < n && s[indent] == ' ')
        {
            indent++;
        }

        if ((state & 1) != 0)
        {
            char fc = (state & 2) != 0 ? '~' : '`';
            int len = state >> 2;
            if (indent <= 3 && Lex.At(s, indent) == fc)
            {
                int run = 0;
                while (Lex.At(s, indent + run) == fc)
                {
                    run++;
                }

                if (run >= len && Lex.SkipSpace(s, indent + run) >= n)
                {
                    o.Add(0, n, CodeTokenKind.Meta);
                    return 0;
                }
            }

            return state;
        }

        if (indent <= 3 && Lex.At(s, indent) is '`' or '~')
        {
            char fc = s[indent];
            int run = 0;
            while (Lex.At(s, indent + run) == fc)
            {
                run++;
            }

            // A backtick fence's info string has no backticks, else it is an inline code span.
            if (run >= 3 && (fc == '~' || s[(indent + run)..].IndexOf('`') < 0))
            {
                o.Add(0, n, CodeTokenKind.Meta);
                return 1 | (fc == '~' ? 2 : 0) | (Math.Min(run, 1 << 20) << 2);
            }
        }

        if (indent <= 3 && Lex.At(s, indent) == '#')
        {
            int h = 0;
            while (Lex.At(s, indent + h) == '#')
            {
                h++;
            }

            if (h <= 6 && (indent + h >= n || Lex.IsSpace(Lex.At(s, indent + h))))
            {
                o.Add(indent, n, CodeTokenKind.Heading);
                return 0;
            }
        }

        if (IsRule(s, indent))
        {
            o.Add(indent, n, CodeTokenKind.Meta);
            return 0;
        }

        int i = indent;
        // Block quote markers and list markers.
        while (i < n)
        {
            if (s[i] == '>')
            {
                o.Add(i, i + 1, CodeTokenKind.Meta);
                i = Lex.SkipSpace(s, i + 1);
            }
            else if (s[i] is '-' or '*' or '+' && Lex.IsSpace(Lex.At(s, i + 1)))
            {
                o.Add(i, i + 1, CodeTokenKind.Meta);
                i = Lex.SkipSpace(s, i + 1);
                if (Lex.At(s, i) == '[' && Lex.At(s, i + 1) is ' ' or 'x' or 'X' && Lex.At(s, i + 2) == ']')
                {
                    o.Add(i, i + 3, CodeTokenKind.Meta);
                    i += 3;
                }

                break;
            }
            else if (char.IsAsciiDigit(s[i]))
            {
                int e = i;
                while (e < n && e - i < 9 && char.IsAsciiDigit(s[e]))
                {
                    e++;
                }

                if (e < n && s[e] is '.' or ')' && Lex.IsSpace(Lex.At(s, e + 1)))
                {
                    o.Add(i, e + 1, CodeTokenKind.Meta);
                    i = Lex.SkipSpace(s, e + 1);
                }

                break;
            }
            else
            {
                break;
            }
        }

        if (IsTableRule(s, i))
        {
            o.Add(i, n, CodeTokenKind.Meta);
            return 0;
        }

        Inline(s, i, ref o);
        return 0;
    }

    private static bool IsRule(ReadOnlySpan<char> s, int i)
    {
        if (i >= s.Length || s[i] is not ('-' or '*' or '_'))
        {
            return false;
        }

        char c = s[i];
        int count = 0;
        for (; i < s.Length; i++)
        {
            if (s[i] == c)
            {
                count++;
            }
            else if (!Lex.IsSpace(s[i]))
            {
                return false;
            }
        }

        return count >= 3;
    }

    private static bool IsTableRule(ReadOnlySpan<char> s, int i)
    {
        bool dash = false;
        bool bar = false;
        for (; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '-')
            {
                dash = true;
            }
            else if (c == '|')
            {
                bar = true;
            }
            else if (c is not (':' or ' ' or '\t' or '\r'))
            {
                return false;
            }
        }

        return dash && bar;
    }

    private static void Inline(ReadOnlySpan<char> s, int i, ref Sink o)
    {
        int n = s.Length;
        int closeAt = -2;
        int parenAt = -2;
        int failedRuns = 0;
        while (i < n)
        {
            char c = s[i];
            if (c == '\\')
            {
                i += 2;
            }
            else if (c == '`')
            {
                int run = 1;
                while (Lex.At(s, i + run) == '`')
                {
                    run++;
                }

                int bit = run < 31 ? 1 << run : 0;
                int e = -1;
                if ((failedRuns & bit) == 0)
                {
                    e = FindRun(s, i + run, run);
                    if (e < 0)
                    {
                        failedRuns |= bit;
                    }
                }

                if (e < 0)
                {
                    i += run;
                }
                else
                {
                    o.Add(i, e, CodeTokenKind.StringLiteral);
                    i = e;
                }
            }
            else if (c == '[')
            {
                if (closeAt < i)
                {
                    int e = s[i..].IndexOf(']');
                    closeAt = e < 0 ? int.MaxValue : i + e;
                }

                if (closeAt == int.MaxValue)
                {
                    i++;
                    continue;
                }

                int close = closeAt;
                if (Lex.At(s, close + 1) == '(')
                {
                    if (parenAt < close)
                    {
                        int e = s[(close + 2)..].IndexOf(')');
                        parenAt = e < 0 ? int.MaxValue : close + 2 + e;
                    }

                    if (parenAt != int.MaxValue)
                    {
                        o.Add(i + 1, close, CodeTokenKind.Function);
                        o.Add(close + 2, parenAt, CodeTokenKind.Meta);
                        i = parenAt + 1;
                        continue;
                    }
                }

                i++;
            }
            else
            {
                i++;
            }
        }
    }

    private static int FindRun(ReadOnlySpan<char> s, int from, int run)
    {
        int i = from;
        while (i < s.Length)
        {
            int q = s[i..].IndexOf('`');
            if (q < 0)
            {
                return -1;
            }

            i += q;
            int len = 0;
            while (Lex.At(s, i + len) == '`')
            {
                len++;
            }

            if (len == run)
            {
                return i + len;
            }

            i += len;
        }

        return -1;
    }
}
