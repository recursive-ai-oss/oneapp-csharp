namespace OneApp.Kit;

/// <summary>
/// HTML and XML (the HTML and XML specifications' tokenizer states, simplified). State: bits 0-2 the mode (0 text, 1 comment, 2 inside a tag, 3 double-quoted attribute value,
/// 4 single-quoted value, 5 script content, 6 style content, 7 declaration); bits 3-4 which raw-text element the tag being read opened (1 script, 2 style); bit 5 set while
/// reading a closing tag; the bits above hold the nested language's state while in script or style content.
/// </summary>
internal static class HtmlLexer
{
    public static int Line(ReadOnlySpan<char> s, int state, ref Sink o)
    {
        int n = s.Length;
        int i = 0;
        int mode = state & 7;
        int raw = (state >> 3) & 3;
        bool closing = (state & 32) != 0;
        int inner = state >> 6;
        while (i < n)
        {
            switch (mode)
            {
                case 0:
                    i = Text(s, i, ref o, ref mode, ref raw, ref closing);
                    break;

                case 1:
                {
                    int e = s[i..].IndexOf("-->");
                    if (e < 0)
                    {
                        o.Add(i, n, CodeTokenKind.Comment);
                        return Pack(1, 0, false, 0);
                    }

                    o.Add(i, i + e + 3, CodeTokenKind.Comment);
                    i += e + 3;
                    mode = 0;
                    break;
                }

                case 7:
                {
                    int e = s[i..].IndexOf('>');
                    if (e < 0)
                    {
                        o.Add(i, n, CodeTokenKind.Meta);
                        return Pack(7, 0, false, 0);
                    }

                    o.Add(i, i + e + 1, CodeTokenKind.Meta);
                    i += e + 1;
                    mode = 0;
                    break;
                }

                case 2:
                    i = Tag(s, i, ref o, ref mode, ref raw, ref closing);
                    break;

                case 3:
                case 4:
                {
                    char q = mode == 3 ? '"' : '\'';
                    int e = s[i..].IndexOf(q);
                    if (e < 0)
                    {
                        o.Add(i, n, CodeTokenKind.StringLiteral);
                        return Pack(mode, raw, closing, 0);
                    }

                    o.Add(i, i + e + 1, CodeTokenKind.StringLiteral);
                    i += e + 1;
                    mode = 2;
                    break;
                }

                default:
                {
                    // Script and style content: the nested language runs up to the matching end tag.
                    string endTag = mode == 5 ? "</script" : "</style";
                    int e = s[i..].IndexOf(endTag, StringComparison.OrdinalIgnoreCase);
                    int stop = e < 0 ? n : i + e;
                    if (stop > i)
                    {
                        var inside = s[i..stop];
                        o.Shift = i;
                        inner = mode == 5 ? ScanNested(inside, inner, ref o, true) : ScanNested(inside, inner, ref o, false);
                        o.Shift = 0;
                    }

                    if (e < 0)
                    {
                        return Pack(mode, 0, false, inner);
                    }

                    i = stop;
                    inner = 0;
                    mode = 0;
                    break;
                }
            }
        }

        return Pack(mode, raw, closing, inner);
    }

    private static int ScanNested(ReadOnlySpan<char> s, int state, ref Sink o, bool script)
    {
        return script ? JavaScriptLexer.Line(s, state, ref o, false) : CssLexer.Line(s, state, ref o);
    }

    private static int Pack(int mode, int raw, bool closing, int inner) => mode | (raw << 3) | (closing ? 32 : 0) | (inner << 6);

    private static int Text(ReadOnlySpan<char> s, int i, ref Sink o, ref int mode, ref int raw, ref bool closing)
    {
        int n = s.Length;
        int next = s[i..].IndexOfAny('<', '&');
        if (next < 0)
        {
            return n;
        }

        i += next;
        if (s[i] == '&')
        {
            int limit = Math.Min(n, i + 12);
            int e = i + 1;
            while (e < limit && (char.IsAsciiLetterOrDigit(s[e]) || s[e] == '#'))
            {
                e++;
            }

            if (e < n && e > i + 1 && s[e] == ';' && e < limit)
            {
                o.Add(i, e + 1, CodeTokenKind.Constant);
                return e + 1;
            }

            return i + 1;
        }

        char c = Lex.At(s, i + 1);
        if (c == '!' || c == '?')
        {
            if (c == '!' && Lex.At(s, i + 2) == '-' && Lex.At(s, i + 3) == '-')
            {
                o.Add(i, i + 4, CodeTokenKind.Comment);
                mode = 1;
                return i + 4;
            }

            o.Add(i, i + 2, CodeTokenKind.Meta);
            mode = 7;
            return i + 2;
        }

        bool close = c == '/';
        int nameStart = i + (close ? 2 : 1);
        if (!char.IsAsciiLetter(Lex.At(s, nameStart)) && Lex.At(s, nameStart) != '_')
        {
            return i + 1;
        }

        int ne = nameStart;
        while (ne < n && !Lex.IsSpace(s[ne]) && s[ne] is not ('/' or '>' or '<'))
        {
            ne++;
        }

        o.Add(i, nameStart, CodeTokenKind.Punctuation);
        o.Add(nameStart, ne, CodeTokenKind.Tag);
        ReadOnlySpan<char> name = s.Slice(nameStart, ne - nameStart);
        raw = 0;
        if (!close)
        {
            if (name.Equals("script", StringComparison.OrdinalIgnoreCase))
            {
                raw = 1;
            }
            else if (name.Equals("style", StringComparison.OrdinalIgnoreCase))
            {
                raw = 2;
            }
        }

        closing = close;
        mode = 2;
        return ne;
    }

    private static int Tag(ReadOnlySpan<char> s, int i, ref Sink o, ref int mode, ref int raw, ref bool closing)
    {
        int n = s.Length;
        char c = s[i];
        if (Lex.IsSpace(c))
        {
            return Lex.SkipSpace(s, i);
        }

        if (c == '>')
        {
            o.Add(i, i + 1, CodeTokenKind.Punctuation);
            mode = raw == 1 ? 5 : raw == 2 ? 6 : 0;
            raw = 0;
            return i + 1;
        }

        if (c == '/' && Lex.At(s, i + 1) == '>')
        {
            o.Add(i, i + 2, CodeTokenKind.Punctuation);
            mode = 0;
            raw = 0;
            return i + 2;
        }

        if (c == '=')
        {
            o.Add(i, i + 1, CodeTokenKind.Punctuation);
            int p = Lex.SkipSpace(s, i + 1);
            char q = Lex.At(s, p);
            if (q is not ('"' or '\'' or '>' or '\0'))
            {
                // An unquoted value runs to white space or the end of the tag.
                int e = p;
                while (e < n && !Lex.IsSpace(s[e]) && s[e] != '>')
                {
                    e++;
                }

                o.Add(p, e, CodeTokenKind.StringLiteral);
                return e;
            }

            return i + 1;
        }

        if (c is '"' or '\'')
        {
            int e = s[(i + 1)..].IndexOf(c);
            if (e < 0)
            {
                o.Add(i, n, CodeTokenKind.StringLiteral);
                mode = c == '"' ? 3 : 4;
                return n;
            }

            o.Add(i, i + 1 + e + 1, CodeTokenKind.StringLiteral);
            return i + 1 + e + 1;
        }

        if (c == '<')
        {
            // A new tag opened before this one closed: give up on the old one.
            mode = 0;
            raw = 0;
            return i;
        }

        int end = i + 1;
        while (end < n && !Lex.IsSpace(s[end]) && s[end] is not ('=' or '>' or '"' or '\'' or '<') && !(s[end] == '/' && Lex.At(s, end + 1) == '>'))
        {
            end++;
        }

        o.Add(i, end, closing ? CodeTokenKind.Plain : CodeTokenKind.Attribute);
        return end;
    }
}

/// <summary>CSS (CSS Syntax and Selectors). State: bit 0 inside a comment, bit 1 reading a declaration's value, the bits above the brace depth.</summary>
internal static class CssLexer
{
    public static int Line(ReadOnlySpan<char> s, int state, ref Sink o)
    {
        int n = s.Length;
        int i = 0;
        bool inValue = (state & 2) != 0;
        int depth = state >> 2;
        int parens = 0;
        if ((state & 1) != 0)
        {
            int e = BlockEnd(s, 0);
            if (e < 0)
            {
                o.Add(0, n, CodeTokenKind.Comment);
                return state;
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
            else if (c == '/' && Lex.At(s, i + 1) == '*')
            {
                int e = BlockEnd(s, i + 2);
                if (e < 0)
                {
                    o.Add(i, n, CodeTokenKind.Comment);
                    return Pack(true, inValue, depth);
                }

                o.Add(i, e, CodeTokenKind.Comment);
                i = e;
            }
            else if (c is '"' or '\'')
            {
                int e = Lex.ScanQuoted(s, i + 1, c);
                int end = e < 0 ? n : e;
                o.Add(i, end, CodeTokenKind.StringLiteral);
                i = end;
            }
            else if (c == '{')
            {
                depth = Math.Min(depth + 1, 4000);
                inValue = false;
                o.Add(i, i + 1, CodeTokenKind.Punctuation);
                i++;
            }
            else if (c == '}')
            {
                depth = Math.Max(depth - 1, 0);
                inValue = false;
                o.Add(i, i + 1, CodeTokenKind.Punctuation);
                i++;
            }
            else if (c == ';')
            {
                inValue = false;
                o.Add(i, i + 1, CodeTokenKind.Punctuation);
                i++;
            }
            else if (c == '(')
            {
                parens++;
                o.Add(i, i + 1, CodeTokenKind.Punctuation);
                i++;
            }
            else if (c == ')')
            {
                parens = Math.Max(parens - 1, 0);
                o.Add(i, i + 1, CodeTokenKind.Punctuation);
                i++;
            }
            else if (c == '@' && IsIdentStart(s, i + 1))
            {
                int e = IdentEnd(s, i + 1);
                o.Add(i, e, CodeTokenKind.Keyword);
                i = e;
            }
            else if (c == '#')
            {
                int e = i + 1;
                while (e < n && (char.IsAsciiLetterOrDigit(s[e]) || s[e] is '_' or '-'))
                {
                    e++;
                }

                o.Add(i, e, inValue || parens > 0 ? CodeTokenKind.Number : CodeTokenKind.Type);
                i = e;
            }
            else if (c == '!')
            {
                int e = i + 1;
                while (e < n && char.IsAsciiLetter(s[e]))
                {
                    e++;
                }

                o.Add(i, e, e > i + 1 ? CodeTokenKind.Keyword : CodeTokenKind.Operator);
                i = e;
            }
            else if (char.IsAsciiDigit(c) || ((c is '.' or '-' or '+') && (char.IsAsciiDigit(Lex.At(s, i + 1)) || (c != '.' && Lex.At(s, i + 1) == '.' && char.IsAsciiDigit(Lex.At(s, i + 2))))) && (inValue || parens > 0 || c != '.'))
            {
                int e = i + 1;
                while (e < n && (char.IsAsciiDigit(s[e]) || (s[e] == '.' && char.IsAsciiDigit(Lex.At(s, e + 1)))))
                {
                    e++;
                }

                if (e < n && s[e] is 'e' or 'E' && (char.IsAsciiDigit(Lex.At(s, e + 1)) || (Lex.At(s, e + 1) is '+' or '-' && char.IsAsciiDigit(Lex.At(s, e + 2)))))
                {
                    e += 2;
                    while (e < n && char.IsAsciiDigit(s[e]))
                    {
                        e++;
                    }
                }

                if (e < n && s[e] == '%')
                {
                    e++;
                }
                else
                {
                    while (e < n && char.IsAsciiLetter(s[e]))
                    {
                        e++;
                    }
                }

                o.Add(i, e, CodeTokenKind.Number);
                i = e;
            }
            else if (c == '.' && IsIdentStart(s, i + 1) && !inValue)
            {
                int e = IdentEnd(s, i + 1);
                o.Add(i, e, CodeTokenKind.Type);
                i = e;
            }
            else if (c == ':' && !inValue && IsIdentStart(s, i + (Lex.At(s, i + 1) == ':' ? 2 : 1)))
            {
                // A pseudo-class or pseudo-element in a selector.
                int e = IdentEnd(s, i + (Lex.At(s, i + 1) == ':' ? 2 : 1));
                o.Add(i, e, CodeTokenKind.Function);
                i = e;
            }
            else if (IsIdentStart(s, i))
            {
                int e = IdentEnd(s, i);
                int p = Lex.SkipSpace(s, e);
                bool custom = e - i >= 2 && s[i] == '-' && s[i + 1] == '-';
                if (!inValue && Lex.At(s, p) == ':' && (depth > 0 || parens > 0) && (parens > 0 || IsDeclaration(s, p + 1)))
                {
                    o.Add(i, e, custom ? CodeTokenKind.Variable : CodeTokenKind.Property);
                    o.Add(p, p + 1, CodeTokenKind.Punctuation);
                    i = p + 1;
                    inValue = parens == 0;
                }
                else if (custom)
                {
                    o.Add(i, e, CodeTokenKind.Variable);
                    i = e;
                }
                else if (inValue || parens > 0)
                {
                    if (Lex.At(s, e) == '(')
                    {
                        o.Add(i, e, CodeTokenKind.Function);
                    }

                    i = e;
                }
                else
                {
                    o.Add(i, e, CodeTokenKind.Tag);
                    i = e;
                }
            }
            else
            {
                o.Add(i, i + 1, c is ',' or '[' or ']' ? CodeTokenKind.Punctuation : CodeTokenKind.Operator);
                i++;
            }
        }

        return Pack(false, inValue, depth);
    }

    private static int Pack(bool comment, bool inValue, int depth) => (comment ? 1 : 0) | (inValue ? 2 : 0) | (depth << 2);

    // After "name:" decides between a declaration and a selector like "a:hover {": a declaration has no "{" before its ";" or "}".
    // Looks at most 200 characters ahead so the check costs a constant.
    private static bool IsDeclaration(ReadOnlySpan<char> s, int from)
    {
        int limit = Math.Min(s.Length, from + 200);
        for (int i = from; i < limit; i++)
        {
            char c = s[i];
            if (c == '{')
            {
                return false;
            }

            if (c is ';' or '}')
            {
                return true;
            }
        }

        return true;
    }

    private static bool IsIdentStart(ReadOnlySpan<char> s, int i)
    {
        char c = Lex.At(s, i);
        return char.IsAsciiLetter(c) || c == '_' || c > 127 || c == '\\' || (c == '-' && (char.IsAsciiLetter(Lex.At(s, i + 1)) || Lex.At(s, i + 1) is '-' or '_' || Lex.At(s, i + 1) > 127));
    }

    private static int IdentEnd(ReadOnlySpan<char> s, int i)
    {
        while (i < s.Length)
        {
            char c = s[i];
            if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_' || c > 127)
            {
                i++;
            }
            else if (c == '\\')
            {
                i = Math.Min(i + 2, s.Length);
            }
            else
            {
                break;
            }
        }

        return i;
    }

    private static int BlockEnd(ReadOnlySpan<char> s, int from)
    {
        int e = from <= s.Length ? s[from..].IndexOf("*/") : -1;
        return e < 0 ? -1 : from + e + 2;
    }
}
