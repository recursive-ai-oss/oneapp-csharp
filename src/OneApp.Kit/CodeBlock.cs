using OneUI.Components;

namespace OneApp.Kit;

internal sealed class CodeLine
{
    public int Key { get; init; }
    public int Number { get; init; }
    public string Text { get; init; } = "";
}

/// <summary>
/// A block of code in a monospaced face on the muted surface, with an optional title bar and a copy button. The text is shown as given: the kit does not colour
/// syntax, so apps that want it colour the text themselves and show it in their own markup instead. Long lines scroll sideways, or wrap with <see cref="Wrap"/>.
/// </summary>
/// <remarks>
/// The copy button calls <see cref="OnCopy"/> with the whole text; the kit does not touch the clipboard itself, so the app puts the text where it wants it (OneApp's
/// clipboard, or <c>navigator.clipboard</c> in the browser). The button says "Copied" until it loses focus. All members are for the UI thread.
/// </remarks>
public partial class CodeBlock
{
    /// <summary>The code to show. Line breaks are kept.</summary>
    [Param]
    public partial string Code { get; set; }

    /// <summary>A title for the header, usually a file name; null or empty for no header.</summary>
    [Param]
    public partial string? Title { get; set; }

    /// <summary>The language, set as <c>data-language</c> and as the accessible description of the code; null for none.</summary>
    [Param]
    public partial string? Language { get; set; }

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
    }

    private bool HasHeader => !string.IsNullOrEmpty(Title);

    private IReadOnlyList<CodeLine> Lines
    {
        get
        {
            string[] parts = (Code ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            int count = parts.Length > 1 && parts[^1].Length == 0 ? parts.Length - 1 : parts.Length;
            var list = new List<CodeLine>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(new CodeLine { Key = i, Number = i + 1, Text = parts[i] });
            }

            return list;
        }
    }

    private void Copy()
    {
        OnCopy?.Invoke(Code ?? "");
        Copied = true;
    }

    private void CopyBlurred() => Copied = false;
}
