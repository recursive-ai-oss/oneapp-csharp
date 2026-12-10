using System.Text;

namespace OneApp.Rendering;

/// <summary>
/// A tokenizer for the small, well-formed XML configuration files the platform's font setup uses (fontconfig's <c>fonts.conf</c>, Android's
/// <c>fonts.xml</c>): start tags with attributes, end tags and text. It skips the prolog, comments, a document type declaration and processing
/// instructions, decodes the five predefined entities and reads at most 4 MiB. It is not a validating parser and does not resolve anything.
/// </summary>
internal static class TinyXml
{
    private const int MaxChars = 4 << 20;

    internal enum Kind { Start, End, Text }

    internal readonly record struct Token(Kind Kind, string Name, IReadOnlyDictionary<string, string> Attributes, bool SelfClosing);

    /// <summary>Reads a file as tokens; an unreadable or oversized file gives none.</summary>
    public static List<Token> ReadFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxChars)
            {
                return [];
            }

            return Tokenize(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Splits XML text into tokens. For a text token, <see cref="Token.Name"/> holds the text.</summary>
    public static List<Token> Tokenize(string s)
    {
        var tokens = new List<Token>();
        var none = new Dictionary<string, string>();
        int i = 0;
        while (i < s.Length)
        {
            if (s[i] != '<')
            {
                int end = s.IndexOf('<', i);
                if (end < 0)
                {
                    end = s.Length;
                }

                var text = s.AsSpan(i, end - i).Trim();
                if (text.Length > 0)
                {
                    tokens.Add(new Token(Kind.Text, Decode(text.ToString()), none, false));
                }

                i = end;
                continue;
            }

            if (string.CompareOrdinal(s, i, "<!--", 0, 4) == 0)
            {
                int end = s.IndexOf("-->", i + 4, StringComparison.Ordinal);
                i = end < 0 ? s.Length : end + 3;
            }
            else if (string.CompareOrdinal(s, i, "<?", 0, 2) == 0)
            {
                int end = s.IndexOf("?>", i + 2, StringComparison.Ordinal);
                i = end < 0 ? s.Length : end + 2;
            }
            else if (string.CompareOrdinal(s, i, "<!", 0, 2) == 0)
            {
                // A document type declaration, possibly with an internal subset in brackets.
                int depth = 0;
                int j = i + 2;
                for (; j < s.Length; j++)
                {
                    if (s[j] == '[')
                    {
                        depth++;
                    }
                    else if (s[j] == ']')
                    {
                        depth--;
                    }
                    else if (s[j] == '>' && depth <= 0)
                    {
                        break;
                    }
                }

                i = j + 1;
            }
            else
            {
                int end = TagEnd(s, i);
                if (end < 0)
                {
                    break;
                }

                var body = s.AsSpan(i + 1, end - i - 1);
                if (body.Length > 0 && body[0] == '/')
                {
                    tokens.Add(new Token(Kind.End, body[1..].Trim().ToString(), none, false));
                }
                else
                {
                    bool self = body.Length > 0 && body[^1] == '/';
                    if (self)
                    {
                        body = body[..^1];
                    }

                    int nameEnd = 0;
                    while (nameEnd < body.Length && !char.IsWhiteSpace(body[nameEnd]))
                    {
                        nameEnd++;
                    }

                    tokens.Add(new Token(Kind.Start, body[..nameEnd].ToString(), Attributes(body[nameEnd..]), self));
                }

                i = end + 1;
            }
        }

        return tokens;
    }

    // The '>' that closes a tag, ignoring any inside a quoted attribute value.
    private static int TagEnd(string s, int start)
    {
        char quote = '\0';
        for (int j = start + 1; j < s.Length; j++)
        {
            char c = s[j];
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                return j;
            }
        }

        return -1;
    }

    private static Dictionary<string, string> Attributes(ReadOnlySpan<char> text)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        int i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            int ns = i;
            while (i < text.Length && text[i] != '=' && !char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            var name = text[ns..i].ToString();
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            if (i >= text.Length || text[i] != '=')
            {
                continue;
            }

            i++;
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            if (i >= text.Length || text[i] is not ('"' or '\''))
            {
                continue;
            }

            char q = text[i++];
            int vs = i;
            while (i < text.Length && text[i] != q)
            {
                i++;
            }

            if (name.Length > 0)
            {
                map[name] = Decode(text[vs..Math.Min(i, text.Length)].ToString());
            }

            i++;
        }

        return map;
    }

    private static string Decode(string s)
    {
        if (!s.Contains('&'))
        {
            return s;
        }

        return new StringBuilder(s).Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&amp;", "&").ToString();
    }
}
