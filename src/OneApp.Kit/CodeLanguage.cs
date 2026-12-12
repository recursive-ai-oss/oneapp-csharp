namespace OneApp.Kit;

/// <summary>The languages <see cref="CodeTokenizer"/> and <see cref="CodeBlock"/> colour.</summary>
public enum CodeLanguage
{
    /// <summary>No colouring: every character is <see cref="CodeTokenKind.Plain"/>.</summary>
    PlainText,

    /// <summary>C# (ECMA-334): keywords, strings in all their forms (regular, verbatim, interpolated, raw), char literals, numbers, comments, preprocessor lines.</summary>
    CSharp,

    /// <summary>JavaScript (ECMA-262): keywords, strings, template literals with <c>${}</c> holes, regular expression literals, numbers, comments.</summary>
    JavaScript,

    /// <summary>TypeScript: JavaScript plus the type-level keywords and primitive type names.</summary>
    TypeScript,

    /// <summary>JSON (RFC 8259), tolerating the comments of JSON-with-comments; object keys are <see cref="CodeTokenKind.Property"/>.</summary>
    Json,

    /// <summary>HTML and XML: tags, attributes, values, comments, declarations, entities; <c>script</c> and <c>style</c> content is coloured as JavaScript and CSS.</summary>
    Html,

    /// <summary>CSS: selectors, at-rules, properties, values, numbers with units, colours, comments.</summary>
    Css,

    /// <summary>Shell scripts and command lines (Bash): keywords, commands, options, variables, quoted strings, comments.</summary>
    Bash,

    /// <summary>Python: keywords, strings with prefixes and triple quotes, numbers, decorators, comments.</summary>
    Python,

    /// <summary>YAML: keys, scalars, block scalars, anchors, tags, comments, document markers.</summary>
    Yaml,

    /// <summary>SQL: keywords in any case, types, functions, strings, quoted identifiers, parameters, comments.</summary>
    Sql,

    /// <summary>Markdown: headings, list and quote markers, code spans and fences, links.</summary>
    Markdown,

    /// <summary>Unified diffs and patches: file headers, hunk headers, added and removed lines.</summary>
    Diff,
}

/// <summary>Finds a <see cref="CodeLanguage"/> from the names people write after a code fence or in a file name.</summary>
public static class CodeLanguages
{
    /// <summary>
    /// Maps a language name or file extension to a language, ignoring case, a leading dot and surrounding spaces: <c>cs</c>, <c>c#</c>, <c>csharp</c>, <c>js</c>, <c>jsx</c>,
    /// <c>mjs</c>, <c>ts</c>, <c>tsx</c>, <c>json</c>, <c>jsonc</c>, <c>html</c>, <c>xml</c>, <c>svg</c>, <c>xaml</c>, <c>csproj</c>, <c>css</c>, <c>sh</c>, <c>bash</c>, <c>zsh</c>, <c>shell</c>,
    /// <c>console</c>, <c>py</c>, <c>python</c>, <c>yaml</c>, <c>yml</c>, <c>sql</c>, <c>md</c>, <c>markdown</c>, <c>diff</c>, <c>patch</c>. Anything else, and null, is <see cref="CodeLanguage.PlainText"/>. Any thread.
    /// </summary>
    /// <param name="name">The name, or null.</param>
    public static CodeLanguage Parse(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return CodeLanguage.PlainText;
        }

        ReadOnlySpan<char> n = name.AsSpan().Trim().TrimStart('.');
        if (n.Length == 0 || n.Length > 16)
        {
            return CodeLanguage.PlainText;
        }

        Span<char> lower = stackalloc char[16];
        int len = n.ToLowerInvariant(lower);
        return lower[..len] switch
        {
            "cs" or "c#" or "csharp" or "csx" => CodeLanguage.CSharp,
            "js" or "jsx" or "mjs" or "cjs" or "javascript" or "node" => CodeLanguage.JavaScript,
            "ts" or "tsx" or "mts" or "cts" or "typescript" => CodeLanguage.TypeScript,
            "json" or "jsonc" or "json5" or "jsonl" or "geojson" => CodeLanguage.Json,
            "html" or "htm" or "xhtml" or "xml" or "svg" or "xaml" or "csproj" or "props" or "targets" or "axaml" or "plist" or "xsl" or "xslt" or "vue" => CodeLanguage.Html,
            "css" => CodeLanguage.Css,
            "sh" or "bash" or "zsh" or "shell" or "console" or "shellscript" or "terminal" or "ksh" => CodeLanguage.Bash,
            "py" or "python" or "py3" or "python3" => CodeLanguage.Python,
            "yaml" or "yml" => CodeLanguage.Yaml,
            "sql" or "tsql" or "pgsql" or "psql" or "mysql" or "sqlite" or "plsql" => CodeLanguage.Sql,
            "md" or "markdown" or "mdx" => CodeLanguage.Markdown,
            "diff" or "patch" or "udiff" => CodeLanguage.Diff,
            _ => CodeLanguage.PlainText,
        };
    }
}
