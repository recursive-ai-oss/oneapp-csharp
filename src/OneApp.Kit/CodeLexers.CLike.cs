namespace OneApp.Kit;

/// <summary>C# (ECMA-334). State: 0 normal, 1 inside a block comment, 2 inside a verbatim string, 3 inside a raw string (the opening quote count is in the bits above 4).</summary>
internal static class CSharpLexer
{
    private static readonly WordSet Keywords = new(
        "abstract as base break case catch checked class const continue default delegate do else enum event explicit extern finally fixed for foreach goto if implicit in interface internal is lock namespace new operator out override params private protected public readonly ref return sealed sizeof stackalloc static struct switch this throw try typeof unchecked unsafe using virtual volatile while " +
        "var async await record init yield partial required nameof when where with and or not get set value global file scoped managed unmanaged add remove field");

    private static readonly WordSet Types = new("bool byte char decimal double float int long object sbyte short string uint ulong ushort void nint nuint dynamic");

    private static readonly WordSet Constants = new("true false null");

    public static int Line(ReadOnlySpan<char> s, int state, ref Sink o)
    {
        int n = s.Length;
        int i = 0;
        int mode = state & 15;
        if (mode == 1)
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
        else if (mode == 2)
        {
            int e = VerbatimEnd(s, 0);
            if (e < 0)
            {
                o.Add(0, n, CodeTokenKind.StringLiteral);
                return state;
            }

            o.Add(0, e, CodeTokenKind.StringLiteral);
            i = e;
        }
        else if (mode == 3)
        {
            int q = state >> 4;
            int e = RawEnd(s, 0, q);
            if (e < 0)
            {
                o.Add(0, n, CodeTokenKind.StringLiteral);
                return state;
            }

            o.Add(0, e, CodeTokenKind.StringLiteral);
            i = e;
        }

        bool lineStart = true;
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
            if (c == '/' && Lex.At(s, i + 1) == '/')
            {
                o.Add(i, n, CodeTokenKind.Comment);
                return 0;
            }

            if (c == '/' && Lex.At(s, i + 1) == '*')
            {
                int e = BlockEnd(s, i + 2);
                if (e < 0)
                {
                    o.Add(i, n, CodeTokenKind.Comment);
                    return 1;
                }

                o.Add(i, e, CodeTokenKind.Comment);
                i = e;
                continue;
            }

            if (c == '#' && first)
            {
                o.Add(i, n, CodeTokenKind.Meta);
                return 0;
            }

            if (c is '$' or '@' or '"')
            {
                int p = i;
                bool verbatim = false;
                while (p < n && p - i < 3 && s[p] is '$' or '@')
                {
                    verbatim |= s[p] == '@';
                    p++;
                }

                if (Lex.At(s, p) == '"')
                {
                    int q = 0;
                    while (Lex.At(s, p + q) == '"')
                    {
                        q++;
                    }

                    if (q >= 3)
                    {
                        int e = RawEnd(s, p + q, q);
                        if (e < 0)
                        {
                            o.Add(i, n, CodeTokenKind.StringLiteral);
                            return 3 | (Math.Min(q, 1000) << 4);
                        }

                        o.Add(i, e, CodeTokenKind.StringLiteral);
                        i = e;
                    }
                    else if (verbatim)
                    {
                        int e = VerbatimEnd(s, p + 1);
                        if (e < 0)
                        {
                            o.Add(i, n, CodeTokenKind.StringLiteral);
                            return 2;
                        }

                        o.Add(i, e, CodeTokenKind.StringLiteral);
                        i = e;
                    }
                    else
                    {
                        int e = Lex.ScanQuoted(s, p + 1, '"');
                        o.Add(i, e < 0 ? n : e, CodeTokenKind.StringLiteral);
                        i = e < 0 ? n : e;
                    }

                    continue;
                }

                if (c == '@' && Lex.IsIdStart(Lex.At(s, i + 1)))
                {
                    int e = Lex.ScanIdent(s, i + 1);
                    Word(s, i, e, ref o);
                    i = e;
                    continue;
                }

                o.Add(i, i + 1, CodeTokenKind.Operator);
                i++;
                continue;
            }

            if (c == '\'')
            {
                int e = i + 1;
                int limit = Math.Min(n, i + 12);
                while (e < limit && s[e] != '\'')
                {
                    e += s[e] == '\\' ? 2 : 1;
                }

                if (e < limit && s[e] == '\'')
                {
                    o.Add(i, e + 1, CodeTokenKind.StringLiteral);
                    i = e + 1;
                }
                else
                {
                    i++;
                }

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
                Word(s, i, e, ref o);
                i = e;
                continue;
            }

            o.Add(i, i + 1, c is '{' or '}' or '(' or ')' or '[' or ']' or ';' or ',' or '.' ? CodeTokenKind.Punctuation : CodeTokenKind.Operator);
            i++;
        }

        return 0;
    }

    private static void Word(ReadOnlySpan<char> s, int start, int end, ref Sink o)
    {
        ReadOnlySpan<char> w = s.Slice(start, end - start);
        CodeTokenKind kind = CodeTokenKind.Plain;
        if (w[0] != '@')
        {
            if (Constants.Has(w))
            {
                kind = CodeTokenKind.Constant;
            }
            else if (Types.Has(w))
            {
                kind = CodeTokenKind.Type;
            }
            else if (Keywords.Has(w))
            {
                kind = CodeTokenKind.Keyword;
            }
        }

        if (kind == CodeTokenKind.Plain)
        {
            int p = Lex.SkipSpace(s, end);
            if (Lex.At(s, p) == '(')
            {
                kind = CodeTokenKind.Function;
            }
            else if (Lex.IsPascal(w))
            {
                kind = CodeTokenKind.Type;
            }
        }

        if (kind != CodeTokenKind.Plain)
        {
            o.Add(start, end, kind);
        }
    }

    private static int BlockEnd(ReadOnlySpan<char> s, int from)
    {
        int e = from <= s.Length ? s[from..].IndexOf("*/") : -1;
        return e < 0 ? -1 : from + e + 2;
    }

    private static int VerbatimEnd(ReadOnlySpan<char> s, int from)
    {
        int i = from;
        while (i < s.Length)
        {
            int q = s[i..].IndexOf('"');
            if (q < 0)
            {
                return -1;
            }

            i += q;
            if (Lex.At(s, i + 1) == '"')
            {
                i += 2;
                continue;
            }

            return i + 1;
        }

        return -1;
    }

    private static int RawEnd(ReadOnlySpan<char> s, int from, int quotes)
    {
        int i = from;
        while (i < s.Length)
        {
            int q = s[i..].IndexOf('"');
            if (q < 0)
            {
                return -1;
            }

            i += q;
            int run = 0;
            while (Lex.At(s, i + run) == '"')
            {
                run++;
            }

            if (run >= quotes)
            {
                return i + run;
            }

            i += run;
        }

        return -1;
    }
}

/// <summary>
/// JavaScript (ECMA-262) and TypeScript. State: the low two bits are the mode (0 normal, 1 block comment, 2 template literal); above them is the stack of open braces, a
/// leading 1 as sentinel, one bit per brace that is 1 when it is a template literal's <c>${</c>.
/// </summary>
internal static class JavaScriptLexer
{
    private static readonly WordSet Keywords = new(
        "break case catch class const continue debugger default delete do else export extends finally for function if import in instanceof let new of return super switch this throw try typeof var void while with yield async await static get set");

    private static readonly WordSet TsKeywords = new(
        "interface type enum implements namespace declare readonly abstract private protected public keyof infer satisfies is module override as from asserts");

    private static readonly WordSet Types = new("string number boolean any unknown never object symbol bigint");

    private static readonly WordSet Constants = new("true false null undefined NaN Infinity");

    // A slash after one of these starts a regular expression, not a division.
    private static readonly WordSet RegexAfter = new("return typeof instanceof in of new delete void throw case do else yield await");

    private const int MaxStack = 1 << 19;

    public static int Line(ReadOnlySpan<char> s, int state, ref Sink o, bool ts)
    {
        int n = s.Length;
        int i = 0;
        int mode = state & 3;
        int stack = state >> 2;
        if (stack == 0)
        {
            stack = 1;
        }

        if (mode == 1)
        {
            int e = BlockEnd(s, 0);
            if (e < 0)
            {
                o.Add(0, n, CodeTokenKind.Comment);
                return state;
            }

            o.Add(0, e, CodeTokenKind.Comment);
            i = e;
            mode = 0;
        }

        bool regexOk = true;
        bool afterFunction = false;
        char lastSig = '\0';
        if (mode == 2)
        {
            i = Template(s, 0, ref o, ref stack, out bool open);
            mode = open ? 2 : 0;
            regexOk = false;
            lastSig = '`';
        }

        while (i < n)
        {
            char c = s[i];
            if (Lex.IsSpace(c))
            {
                i++;
                continue;
            }

            if (!(Lex.IsIdStart(c) || c == '*'))
            {
                afterFunction = false;
            }

            if (c == '/' && Lex.At(s, i + 1) == '/')
            {
                o.Add(i, n, CodeTokenKind.Comment);
                return Encode(0, stack);
            }

            if (c == '/' && Lex.At(s, i + 1) == '*')
            {
                int e = BlockEnd(s, i + 2);
                if (e < 0)
                {
                    o.Add(i, n, CodeTokenKind.Comment);
                    return Encode(1, stack);
                }

                o.Add(i, e, CodeTokenKind.Comment);
                i = e;
                continue;
            }

            if (c is '"' or '\'')
            {
                int e = Lex.ScanQuoted(s, i + 1, c);
                int end = e < 0 ? n : e;
                o.Add(i, end, CodeTokenKind.StringLiteral);
                i = end;
                regexOk = false;
                lastSig = c;
                continue;
            }

            if (c == '`')
            {
                int start = i;
                i = Template(s, i + 1, ref o, ref stack, out bool open, start);
                if (open)
                {
                    return Encode(2, stack);
                }

                regexOk = false;
                lastSig = '`';
                continue;
            }

            if (c == '/' && regexOk)
            {
                int e = RegexEnd(s, i + 1);
                if (e > 0)
                {
                    o.Add(i, e, CodeTokenKind.StringLiteral);
                    i = e;
                    regexOk = false;
                    lastSig = '/';
                    continue;
                }
            }

            if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(Lex.At(s, i + 1))))
            {
                int e = Lex.ScanNumber(s, i);
                o.Add(i, e, CodeTokenKind.Number);
                i = e;
                regexOk = false;
                lastSig = '0';
                continue;
            }

            if (Lex.IsIdStart(c) || c == '#')
            {
                int e = Lex.ScanIdent(s, c == '#' ? i + 1 : i);
                if (e == i + 1 && c == '#')
                {
                    o.Add(i, e, CodeTokenKind.Operator);
                    i = e;
                    continue;
                }

                ReadOnlySpan<char> w = s.Slice(i, e - i);
                CodeTokenKind kind = CodeTokenKind.Plain;
                bool keyword = false;
                if (Constants.Has(w))
                {
                    kind = CodeTokenKind.Constant;
                }
                else if (ts && Types.Has(w))
                {
                    kind = CodeTokenKind.Type;
                }
                else if (Keywords.Has(w) || (ts && TsKeywords.Has(w)))
                {
                    // get/set/of/static/async are plain names when something like a call or an assignment follows.
                    kind = CodeTokenKind.Keyword;
                    keyword = true;
                }

                int p = Lex.SkipSpace(s, e);
                char after = Lex.At(s, p);
                if (kind == CodeTokenKind.Plain || (keyword && w is "get" or "set" or "of" or "from" or "as" or "type" or "async" or "static" && (after is '(' or '=' or ',' or ')' or '.' or ';' or ':')))
                {
                    kind = CodeTokenKind.Plain;
                    keyword = false;
                    if (after == ':' && Lex.At(s, p + 1) != ':' && lastSig is '{' or ',' or '\0')
                    {
                        kind = CodeTokenKind.Property;
                    }
                    else if (after == '(' || afterFunction)
                    {
                        kind = CodeTokenKind.Function;
                    }
                    else if (Lex.IsPascal(w))
                    {
                        kind = CodeTokenKind.Type;
                    }
                }

                if (kind != CodeTokenKind.Plain)
                {
                    o.Add(i, e, kind);
                }

                regexOk = keyword && RegexAfter.Has(w);
                afterFunction = keyword && w is "function";
                lastSig = 'a';
                i = e;
                continue;
            }

            if (c == '{')
            {
                if (stack < MaxStack)
                {
                    stack <<= 1;
                }

                o.Add(i, i + 1, CodeTokenKind.Punctuation);
                regexOk = true;
                lastSig = '{';
                i++;
                continue;
            }

            if (c == '}')
            {
                o.Add(i, i + 1, CodeTokenKind.Punctuation);
                i++;
                if (stack > 1)
                {
                    bool hole = (stack & 1) != 0;
                    stack >>= 1;
                    if (hole)
                    {
                        i = Template(s, i, ref o, ref stack, out bool open);
                        if (open)
                        {
                            return Encode(2, stack);
                        }

                        regexOk = false;
                        lastSig = '`';
                        continue;
                    }
                }

                regexOk = false;
                lastSig = '}';
                continue;
            }

            if (c is ')' or ']')
            {
                regexOk = false;
            }
            else
            {
                regexOk = true;
            }

            o.Add(i, i + 1, c is '(' or ')' or '[' or ']' or ';' or ',' or '.' ? CodeTokenKind.Punctuation : CodeTokenKind.Operator);
            lastSig = c;
            i++;
        }

        return Encode(0, stack);
    }

    private static int Encode(int mode, int stack) => mode | ((stack == 1 ? 0 : stack) << 2);

    // Scans template text from `from` until the closing backtick or a ${ hole; paints it as a string. open is true when the line ended inside the template.
    private static int Template(ReadOnlySpan<char> s, int from, ref Sink o, ref int stack, out bool open, int paintFrom = -1)
    {
        int i = from;
        int start = paintFrom >= 0 ? paintFrom : from;
        open = false;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '\\')
            {
                i += 2;
            }
            else if (c == '`')
            {
                o.Add(start, i + 1, CodeTokenKind.StringLiteral);
                return i + 1;
            }
            else if (c == '$' && Lex.At(s, i + 1) == '{')
            {
                o.Add(start, i, CodeTokenKind.StringLiteral);
                o.Add(i, i + 2, CodeTokenKind.Punctuation);
                if (stack < MaxStack)
                {
                    stack = (stack << 1) | 1;
                }

                return i + 2;
            }
            else
            {
                i++;
            }
        }

        o.Add(start, s.Length, CodeTokenKind.StringLiteral);
        open = true;
        return s.Length;
    }

    // Returns the end of a regular expression literal whose body starts at `from`, or -1. Looks at most 512 characters ahead so failing guesses cost a constant each.
    private static int RegexEnd(ReadOnlySpan<char> s, int from)
    {
        int limit = Math.Min(s.Length, from + 512);
        bool cls = false;
        int i = from;
        if (Lex.At(s, i) is ' ' or '=' or '*' or '/')
        {
            return -1;
        }

        while (i < limit)
        {
            char c = s[i];
            if (c == '\\')
            {
                i += 2;
                continue;
            }

            if (c == '[')
            {
                cls = true;
            }
            else if (c == ']')
            {
                cls = false;
            }
            else if (c == '/' && !cls)
            {
                i++;
                while (i < s.Length && char.IsAsciiLetter(s[i]))
                {
                    i++;
                }

                return i;
            }

            i++;
        }

        return -1;
    }

    private static int BlockEnd(ReadOnlySpan<char> s, int from)
    {
        int e = from <= s.Length ? s[from..].IndexOf("*/") : -1;
        return e < 0 ? -1 : from + e + 2;
    }
}
