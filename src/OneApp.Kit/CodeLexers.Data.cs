namespace OneApp.Kit;

/// <summary>JSON (RFC 8259) with the comments of JSON-with-comments. State: 1 inside a block comment.</summary>
internal static class JsonLexer
{
    public static int Line(ReadOnlySpan<char> s, int state, ref Sink o)
    {
        int n = s.Length;
        int i = 0;
        if (state == 1)
        {
            int e = BlockEnd(s, 0);
            if (e < 0)
            {
                o.Add(0, n, CodeTokenKind.Comment);
                return 1;
            }

            o.Add(0, e, CodeTokenKind.Comment);
            i = e;
        }

        while (i < n)
        {
            char c = s[i];
            if (Lex.IsSpace(c))
            {
                i++;
            }
            else if (c == '/' && Lex.At(s, i + 1) == '/')
            {
                o.Add(i, n, CodeTokenKind.Comment);
                return 0;
            }
            else if (c == '/' && Lex.At(s, i + 1) == '*')
            {
                int e = BlockEnd(s, i + 2);
                if (e < 0)
                {
                    o.Add(i, n, CodeTokenKind.Comment);
                    return 1;
                }

                o.Add(i, e, CodeTokenKind.Comment);
                i = e;
            }
            else if (c is '"' or '\'')
            {
                int e = Lex.ScanQuoted(s, i + 1, c);
                int end = e < 0 ? n : e;
                int p = Lex.SkipSpace(s, end);
                o.Add(i, end, Lex.At(s, p) == ':' ? CodeTokenKind.Property : CodeTokenKind.StringLiteral);
                i = end;
            }
            else if (char.IsAsciiDigit(c) || (c == '-' && char.IsAsciiDigit(Lex.At(s, i + 1))) || (c == '.' && char.IsAsciiDigit(Lex.At(s, i + 1))))
            {
                int e = i + 1;
                while (e < n && (char.IsAsciiLetterOrDigit(s[e]) || s[e] == '.' || (s[e] is '+' or '-' && s[e - 1] is 'e' or 'E')))
                {
                    e++;
                }

                o.Add(i, e, CodeTokenKind.Number);
                i = e;
            }
            else if (char.IsAsciiLetter(c))
            {
                int e = i + 1;
                while (e < n && char.IsAsciiLetterOrDigit(s[e]))
                {
                    e++;
                }

                ReadOnlySpan<char> w = s.Slice(i, e - i);
                if (w is "true" or "false" or "null")
                {
                    o.Add(i, e, CodeTokenKind.Constant);
                }
                else
                {
                    // An unquoted key (JSON5) is a key all the same.
                    int p = Lex.SkipSpace(s, e);
                    if (Lex.At(s, p) == ':')
                    {
                        o.Add(i, e, CodeTokenKind.Property);
                    }
                }

                i = e;
            }
            else
            {
                o.Add(i, i + 1, CodeTokenKind.Punctuation);
                i++;
            }
        }

        return 0;
    }

    private static int BlockEnd(ReadOnlySpan<char> s, int from)
    {
        int e = from <= s.Length ? s[from..].IndexOf("*/") : -1;
        return e < 0 ? -1 : from + e + 2;
    }
}

/// <summary>
/// YAML 1.2 as people write it. State: 0 normal; otherwise bit 0 is set inside a block scalar (<c>|</c> or <c>&gt;</c>) and the bits above hold the column its key sat in, so
/// following lines indented deeper belong to the scalar.
/// </summary>
internal static class YamlLexer
{
    private static readonly WordSet Constants = new("true false null yes no on off ~", ignoreCase: true);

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
            int col = state >> 1;
            bool blank = Lex.SkipSpace(s, 0) >= n;
            if (blank || indent > col)
            {
                o.Add(0, n, CodeTokenKind.StringLiteral);
                return state;
            }
        }

        int i = Lex.SkipSpace(s, 0);
        if (i >= n)
        {
            return 0;
        }

        if (indent == 0 && n >= 3 && (s.StartsWith("---") || s.StartsWith("...")) && (n == 3 || Lex.IsSpace(s[3])))
        {
            o.Add(0, 3, CodeTokenKind.Meta);
            i = 3;
        }
        else if (s[i] == '%' && indent == 0)
        {
            o.Add(0, n, CodeTokenKind.Meta);
            return 0;
        }

        int dashCol = -1;
        // Sequence markers: "- - key: value".
        while (i < n)
        {
            i = Lex.SkipSpace(s, i);
            if (i < n && s[i] == '-' && (i + 1 >= n || Lex.IsSpace(s[i + 1])))
            {
                dashCol = i;
                o.Add(i, i + 1, CodeTokenKind.Punctuation);
                i++;
            }
            else
            {
                break;
            }
        }

        i = Lex.SkipSpace(s, i);
        if (i >= n)
        {
            return 0;
        }

        if (s[i] == '#')
        {
            o.Add(i, n, CodeTokenKind.Comment);
            return 0;
        }

        // A key ends at a colon followed by a space or the end of the line.
        int keyStart = i;
        int colon = FindKeyColon(s, i);
        if (colon >= 0)
        {
            int keyEnd = colon;
            while (keyEnd > keyStart && Lex.IsSpace(s[keyEnd - 1]))
            {
                keyEnd--;
            }

            if (s[keyStart] is '"' or '\'')
            {
                o.Add(keyStart, keyEnd, CodeTokenKind.Property);
            }
            else if (s[keyStart] is '&' or '*' or '!')
            {
                Value(s, keyStart, keyEnd, ref o);
            }
            else
            {
                o.Add(keyStart, keyEnd, CodeTokenKind.Property);
            }

            o.Add(colon, colon + 1, CodeTokenKind.Punctuation);
            i = colon + 1;
            int col = keyStart;
            return ValueAndBlock(s, i, col, ref o);
        }

        int blockCol = dashCol >= 0 ? dashCol : indent;
        return ValueAndBlock(s, i, blockCol, ref o);
    }

    private static int ValueAndBlock(ReadOnlySpan<char> s, int i, int col, ref Sink o)
    {
        int n = s.Length;
        i = Lex.SkipSpace(s, i);
        if (i >= n)
        {
            return 0;
        }

        // Properties before the value: anchors, aliases, tags.
        while (i < n && s[i] is '&' or '!' or '*')
        {
            int e = i + 1;
            while (e < n && !Lex.IsSpace(s[e]) && s[e] is not (',' or ']' or '}'))
            {
                e++;
            }

            o.Add(i, e, s[i] == '!' ? CodeTokenKind.Meta : CodeTokenKind.Variable);
            i = Lex.SkipSpace(s, e);
        }

        if (i >= n)
        {
            return 0;
        }

        if (s[i] is '|' or '>')
        {
            int e = i + 1;
            while (e < n && s[e] is '+' or '-' or >= '0' and <= '9')
            {
                e++;
            }

            o.Add(i, e, CodeTokenKind.Meta);
            int p = Lex.SkipSpace(s, e);
            if (p < n && s[p] == '#')
            {
                o.Add(p, n, CodeTokenKind.Comment);
            }

            return 1 | (Math.Min(col, 100000) << 1);
        }

        Value(s, i, n, ref o);
        return 0;
    }

    // Colours the value part of a line from i: scalars, flow collections, quoted strings, a trailing comment.
    private static void Value(ReadOnlySpan<char> s, int i, int end, ref Sink o)
    {
        while (i < end)
        {
            char c = s[i];
            if (Lex.IsSpace(c))
            {
                i++;
            }
            else if (c == '#' && (i == 0 || Lex.IsSpace(s[i - 1])))
            {
                o.Add(i, end, CodeTokenKind.Comment);
                return;
            }
            else if (c is '"' or '\'')
            {
                int e = c == '"' ? Lex.ScanQuoted(s, i + 1, '"') : SingleEnd(s, i + 1);
                int stop = e < 0 || e > end ? end : e;
                o.Add(i, stop, CodeTokenKind.StringLiteral);
                i = stop;
            }
            else if (c is '[' or ']' or '{' or '}' or ',')
            {
                o.Add(i, i + 1, CodeTokenKind.Punctuation);
                i++;
            }
            else if (c is '&' or '*' or '!' && (i == 0 || Lex.IsSpace(s[i - 1]) || s[i - 1] is '[' or '{' or ','))
            {
                int e = i + 1;
                while (e < end && !Lex.IsSpace(s[e]) && s[e] is not (',' or ']' or '}'))
                {
                    e++;
                }

                o.Add(i, e, c == '!' ? CodeTokenKind.Meta : CodeTokenKind.Variable);
                i = e;
            }
            else
            {
                // A plain scalar runs to a comment, a flow indicator or the end; inside a flow collection ": " also ends it.
                int e = i;
                while (e < end)
                {
                    char d = s[e];
                    if (d is ',' or ']' or '}' or '[' or '{' || (d == '#' && e > 0 && Lex.IsSpace(s[e - 1])))
                    {
                        break;
                    }

                    if (d == ':' && (e + 1 >= end || Lex.IsSpace(s[e + 1])))
                    {
                        break;
                    }

                    e++;
                }

                if (e == i)
                {
                    o.Add(i, i + 1, CodeTokenKind.Punctuation);
                    i++;
                    continue;
                }

                int te = e;
                while (te > i && Lex.IsSpace(s[te - 1]))
                {
                    te--;
                }

                ReadOnlySpan<char> w = s.Slice(i, te - i);
                bool isKey = e < end && s[e] == ':' && (e + 1 >= end || Lex.IsSpace(s[e + 1]));
                CodeTokenKind kind = isKey ? CodeTokenKind.Property : Constants.Has(w) ? CodeTokenKind.Constant : IsNumber(w) ? CodeTokenKind.Number : CodeTokenKind.StringLiteral;
                o.Add(i, te, kind);
                i = e;
                if (i < end && s[i] == ':')
                {
                    o.Add(i, i + 1, CodeTokenKind.Punctuation);
                    i++;
                }
            }
        }
    }

    private static bool IsNumber(ReadOnlySpan<char> w)
    {
        int i = 0;
        if (i < w.Length && w[i] is '+' or '-')
        {
            i++;
        }

        if (i >= w.Length)
        {
            return false;
        }

        if (w[i..] is ".inf" or ".Inf" or ".INF" or ".nan" or ".NaN" or ".NAN")
        {
            return true;
        }

        if (!char.IsAsciiDigit(w[i]) && !(w[i] == '.' && i + 1 < w.Length && char.IsAsciiDigit(w[i + 1])))
        {
            return false;
        }

        int digits = 0;
        for (; i < w.Length; i++)
        {
            char c = w[i];
            if (char.IsAsciiDigit(c))
            {
                digits++;
            }
            else if (!(c is '.' or '_' or 'e' or 'E' or '+' or '-' or 'x' or 'o' || char.IsAsciiHexDigit(c)))
            {
                return false;
            }
        }

        return digits > 0 && (char.IsAsciiDigit(w[^1]) || w.Length > 2 && w[^1] != '-');
    }

    private static int SingleEnd(ReadOnlySpan<char> s, int i)
    {
        while (i < s.Length)
        {
            if (s[i] == '\'')
            {
                if (Lex.At(s, i + 1) == '\'')
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return -1;
    }

    private static int FindKeyColon(ReadOnlySpan<char> s, int i)
    {
        int n = s.Length;
        if (i >= n || s[i] is '[' or '{' or '|' or '>' or '#')
        {
            return -1;
        }

        // An anchor or tag may sit before the key; look past it.
        while (i < n && s[i] is '&' or '!')
        {
            while (i < n && !Lex.IsSpace(s[i]))
            {
                i++;
            }

            i = Lex.SkipSpace(s, i);
        }

        if (i >= n)
        {
            return -1;
        }

        if (s[i] is '"' or '\'')
        {
            int e = s[i] == '"' ? Lex.ScanQuoted(s, i + 1, '"') : SingleEnd(s, i + 1);
            if (e < 0)
            {
                return -1;
            }

            e = Lex.SkipSpace(s, e);
            return Lex.At(s, e) == ':' && (e + 1 >= n || Lex.IsSpace(s[e + 1])) ? e : -1;
        }

        if (s[i] == '?' && (i + 1 >= n || Lex.IsSpace(s[i + 1])))
        {
            return -1;
        }

        for (; i < n; i++)
        {
            char c = s[i];
            if (c == ':' && (i + 1 >= n || Lex.IsSpace(s[i + 1])))
            {
                return i;
            }

            if (c == '#' && i > 0 && Lex.IsSpace(s[i - 1]))
            {
                return -1;
            }
        }

        return -1;
    }
}

/// <summary>SQL. State: 1 inside a block comment, 2 inside a single-quoted string (which may span lines).</summary>
internal static class SqlLexer
{
    private static readonly WordSet Keywords = new(
        "add all alter and any as asc authorization backup begin between break by cascade case check close clustered collate column commit constraint contains continue create cross cursor database declare default delete desc distinct drop else elseif end escape except exec execute exists fetch foreign from full function grant group having identity if ilike in index inner insert intersect into is join key left like limit lock merge natural nocheck not nulls of offset on only open option or order outer over partition pivot primary procedure public references replace return returning revoke right rollback row rows rowcount rule save schema select set some table temp temporary then to top transaction trigger truncate union unique unpivot update use using values view when where while window with work",
        ignoreCase: true);

    private static readonly WordSet Types = new(
        "bigint bigserial binary bit blob bool boolean bytea char character clob date datetime datetime2 dec decimal double float image int int2 int4 int8 integer interval json jsonb long longtext mediumint mediumtext money nchar number numeric nvarchar real serial smallint smallserial text time timestamp timestamptz tinyint uuid varbinary varchar varchar2 xml",
        ignoreCase: true);

    private static readonly WordSet Constants = new("null true false unknown", ignoreCase: true);

    private static readonly WordSet Functions = new(
        "abs avg cast ceil ceiling coalesce concat convert count date_trunc dense_rank extract first_value floor greatest isnull lag last_value lead least length lower ltrim max min now nullif nvl random rank replace round row_number rtrim substr substring sum to_char to_date trim upper",
        ignoreCase: true);

    public static int Line(ReadOnlySpan<char> s, int state, ref Sink o)
    {
        int n = s.Length;
        int i = 0;
        if (state == 1)
        {
            int e = BlockEnd(s, 0);
            if (e < 0)
            {
                o.Add(0, n, CodeTokenKind.Comment);
                return 1;
            }

            o.Add(0, e, CodeTokenKind.Comment);
            i = e;
        }
        else if (state == 2)
        {
            int e = StringEnd(s, 0);
            if (e < 0)
            {
                o.Add(0, n, CodeTokenKind.StringLiteral);
                return 2;
            }

            o.Add(0, e, CodeTokenKind.StringLiteral);
            i = e;
        }

        while (i < n)
        {
            char c = s[i];
            if (Lex.IsSpace(c))
            {
                i++;
            }
            else if (c == '-' && Lex.At(s, i + 1) == '-')
            {
                o.Add(i, n, CodeTokenKind.Comment);
                return 0;
            }
            else if (c == '/' && Lex.At(s, i + 1) == '*')
            {
                int e = BlockEnd(s, i + 2);
                if (e < 0)
                {
                    o.Add(i, n, CodeTokenKind.Comment);
                    return 1;
                }

                o.Add(i, e, CodeTokenKind.Comment);
                i = e;
            }
            else if (c == '\'')
            {
                int e = StringEnd(s, i + 1);
                if (e < 0)
                {
                    o.Add(i, n, CodeTokenKind.StringLiteral);
                    return 2;
                }

                o.Add(i, e, CodeTokenKind.StringLiteral);
                i = e;
            }
            else if (c is '"' or '`' or '[')
            {
                char close = c == '[' ? ']' : c;
                int e = s[(i + 1)..].IndexOf(close);
                int end = e < 0 ? n : i + 1 + e + 1;
                o.Add(i, end, c == '[' && e < 0 ? CodeTokenKind.Punctuation : CodeTokenKind.Property);
                i = c == '[' && e < 0 ? i + 1 : end;
            }
            else if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(Lex.At(s, i + 1))))
            {
                int e = Lex.ScanNumber(s, i);
                o.Add(i, e, CodeTokenKind.Number);
                i = e;
            }
            else if (c is '@' or ':' or '$' or '?')
            {
                int e = i + 1;
                while (e < n && (char.IsAsciiLetterOrDigit(s[e]) || s[e] == '_'))
                {
                    e++;
                }

                if (e > i + 1 || c == '?')
                {
                    o.Add(i, e, CodeTokenKind.Variable);
                }
                else
                {
                    o.Add(i, e, CodeTokenKind.Operator);
                }

                i = e;
            }
            else if (Lex.IsIdStart(c))
            {
                int e = i + 1;
                while (e < n && (char.IsAsciiLetterOrDigit(s[e]) || s[e] == '_' || s[e] > 127 && char.IsLetterOrDigit(s[e])))
                {
                    e++;
                }

                ReadOnlySpan<char> w = s.Slice(i, e - i);
                CodeTokenKind kind = CodeTokenKind.Plain;
                if (Constants.Has(w))
                {
                    kind = CodeTokenKind.Constant;
                }
                else if (Keywords.Has(w))
                {
                    kind = CodeTokenKind.Keyword;
                }
                else if (Types.Has(w))
                {
                    kind = CodeTokenKind.Type;
                }
                else if (Functions.Has(w) || Lex.At(s, Lex.SkipSpace(s, e)) == '(')
                {
                    kind = CodeTokenKind.Function;
                }

                o.Add(i, e, kind);
                i = e;
            }
            else
            {
                o.Add(i, i + 1, c is '(' or ')' or ',' or ';' or '.' ? CodeTokenKind.Punctuation : CodeTokenKind.Operator);
                i++;
            }
        }

        return 0;
    }

    private static int StringEnd(ReadOnlySpan<char> s, int i)
    {
        while (i < s.Length)
        {
            int q = s[i..].IndexOf('\'');
            if (q < 0)
            {
                return -1;
            }

            i += q;
            if (Lex.At(s, i + 1) == '\'')
            {
                i += 2;
                continue;
            }

            return i + 1;
        }

        return -1;
    }

    private static int BlockEnd(ReadOnlySpan<char> s, int from)
    {
        int e = from <= s.Length ? s[from..].IndexOf("*/") : -1;
        return e < 0 ? -1 : from + e + 2;
    }
}
