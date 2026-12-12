namespace OneApp.Kit;

/// <summary>What a stretch of code is, for colouring. <see cref="CodeBlock"/> maps each kind to a <c>--code-*</c> token.</summary>
public enum CodeTokenKind : byte
{
    /// <summary>Anything else: identifiers, whitespace, text.</summary>
    Plain,

    /// <summary>A comment.</summary>
    Comment,

    /// <summary>A reserved or contextual word, or an at-rule.</summary>
    Keyword,

    /// <summary>A string or character literal, or a plain scalar in YAML.</summary>
    StringLiteral,

    /// <summary>A number, with its suffix or unit; a colour literal in CSS.</summary>
    Number,

    /// <summary>A named constant: <c>true</c>, <c>false</c>, <c>null</c>, an entity in HTML.</summary>
    Constant,

    /// <summary>A type name or a primitive type keyword.</summary>
    Type,

    /// <summary>A function or command name where it is called or declared.</summary>
    Function,

    /// <summary>An object key, a CSS property, a YAML key.</summary>
    Property,

    /// <summary>A markup tag name, or a CSS element selector.</summary>
    Tag,

    /// <summary>A markup attribute name, or a command-line option.</summary>
    Attribute,

    /// <summary>A variable, parameter or custom property.</summary>
    Variable,

    /// <summary>Brackets, separators and delimiters. <see cref="CodeBlock"/> draws these in the text colour.</summary>
    Punctuation,

    /// <summary>Operators. <see cref="CodeBlock"/> draws these in the text colour.</summary>
    Operator,

    /// <summary>Preprocessor lines, declarations, document markers, URLs, list markers: text about the text.</summary>
    Meta,

    /// <summary>A heading (Markdown) or a hunk header (diff).</summary>
    Heading,

    /// <summary>An added line in a diff.</summary>
    Added,

    /// <summary>A removed line in a diff.</summary>
    Removed,
}

/// <summary>A run of characters of one kind. Tokens of a tokenized text come in order, never overlap and never span a line break.</summary>
/// <param name="Start">The offset of the first character.</param>
/// <param name="Length">The number of characters, at least 1.</param>
/// <param name="Kind">What the run is.</param>
public readonly record struct CodeToken(int Start, int Length, CodeTokenKind Kind)
{
    /// <summary>The offset after the last character.</summary>
    public int End => Start + Length;
}
