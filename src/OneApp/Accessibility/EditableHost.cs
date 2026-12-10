using System.Text;
using RecursiveAI.OneHtml;

namespace OneApp.Accessibility;

/// <summary>
/// The text of an editing host (an element with <c>contenteditable</c>) as one string with offsets, the way AT-SPI's Text interface sees a text
/// object: the text nodes in order, a line break for each <c>br</c> and one between blocks (HTML-AAM: a block starts a new line). Offsets count
/// UTF-16 code units. The map goes both ways: a boundary point of the page's selection (a node and an offset) to an offset in the text, and an
/// offset back to a point, which is how a client's caret and edits reach the page.
/// </summary>
internal sealed class EditableHost
{
    private readonly List<(Node Node, int Start, int End)> _spans = [];

    private EditableHost(Node host, string text)
    {
        Host = host;
        Text = text;
    }

    /// <summary>The editing host element.</summary>
    public Node Host { get; }

    /// <summary>The flattened text.</summary>
    public string Text { get; }

    /// <summary>Whether an element starts a new line of its own (HTML's block-level content, by its tag).</summary>
    internal static bool IsBlock(string tag) => tag is "div" or "p" or "li" or "ul" or "ol" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6"
        or "blockquote" or "pre" or "section" or "article" or "header" or "footer" or "nav" or "aside" or "tr" or "table" or "dd" or "dt" or "dl" or "figure"
        or "figcaption" or "address" or "hr" or "form" or "fieldset" or "details" or "summary" or "main";

    /// <summary>Reads the text of an editing host.</summary>
    /// <param name="host">The host element, in the page's current document.</param>
    public static EditableHost Read(Node host)
    {
        var sb = new StringBuilder();
        var spans = new List<(Node Node, int Start, int End)>();
        var pendingBreak = false;
        Walk(host);
        var result = new EditableHost(host, sb.ToString());
        result._spans.AddRange(spans);
        return result;

        void Walk(Node n)
        {
            var start = sb.Length;
            var block = n.IsElement && n != host && IsBlock(n.LocalName);
            if (block)
            {
                pendingBreak = true;
            }

            for (var c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.Kind == NodeKind.Text)
                {
                    var data = c.Data;
                    if (data.Length > 0)
                    {
                        if (pendingBreak && sb.Length > 0 && sb[^1] != '\n')
                        {
                            sb.Append('\n');
                        }

                        pendingBreak = false;
                        var s = sb.Length;
                        sb.Append(data);
                        spans.Add((c, s, sb.Length));
                    }
                    else
                    {
                        spans.Add((c, sb.Length, sb.Length));
                    }
                }
                else if (c.IsElement && c.LocalName == "br" && c.NextSibling.IsNull && !c.PreviousSibling.IsNull)
                {
                    // A break ending a line only keeps the line from collapsing; it adds no line of its own (HTML rendering, line breaks).
                    spans.Add((c, sb.Length, sb.Length));
                }
                else if (c.IsElement && c.LocalName == "br")
                {
                    if (pendingBreak && sb.Length > 0 && sb[^1] != '\n')
                    {
                        sb.Append('\n');
                    }

                    pendingBreak = false;
                    var s = sb.Length;
                    sb.Append('\n');
                    spans.Add((c, s, sb.Length));
                }
                else if (c.IsElement)
                {
                    Walk(c);
                }
            }

            if (block)
            {
                pendingBreak = true;
            }

            spans.Add((n, start, sb.Length));
        }
    }

    /// <summary>The text nodes with where each sits in <see cref="Text"/>, in order; a line break between blocks belongs to no node.</summary>
    public IEnumerable<(Node Node, int Start, int End)> TextSpans() => _spans.Where(x => x.Node.Kind == NodeKind.Text && x.End > x.Start);

    /// <summary>The offset in <see cref="Text"/> of a boundary point of a selection; -1 when the point is outside the host.</summary>
    public int OffsetOf(Node node, int offset)
    {
        if (node.IsNull || !(node == Host || Host.Contains(node)))
        {
            return -1;
        }

        if (node.Kind == NodeKind.Text)
        {
            foreach (var (n, s, e) in _spans)
            {
                if (n == node)
                {
                    return Math.Clamp(s + offset, s, e);
                }
            }

            return -1;
        }

        // An element boundary counts children: it is where the offset-th child starts, or where the element ends.
        var i = 0;
        for (var c = node.FirstChild; !c.IsNull; c = c.NextSibling, i++)
        {
            if (i == offset)
            {
                return SpanOf(c)?.Start ?? -1;
            }
        }

        return SpanOf(node)?.End ?? -1;
    }

    private (int Start, int End)? SpanOf(Node n)
    {
        foreach (var (node, s, e) in _spans)
        {
            if (node == n)
            {
                return (s, e);
            }
        }

        return null;
    }

    /// <summary>The boundary point a text offset stands for: inside a text node, else at the host.</summary>
    public (Node Node, int Offset) PointAt(int offset)
    {
        offset = Math.Clamp(offset, 0, Text.Length);
        (Node Node, int Start, int End)? after = null;
        foreach (var span in _spans)
        {
            if (span.Node.Kind != NodeKind.Text)
            {
                continue;
            }

            if (offset >= span.Start && offset < span.End)
            {
                return (span.Node, offset - span.Start);
            }

            if (offset == span.End)
            {
                // The end of a text is also the start of a text that follows directly (inline markup); otherwise the caret stays at this end.
                if (!_spans.Any(x => x.Node.Kind == NodeKind.Text && x.Start == offset && x.End > offset))
                {
                    return (span.Node, span.End - span.Start);
                }
            }

            if (span.Start >= offset && after is null)
            {
                after = span;
            }
        }

        return after is { } a ? (a.Node, 0) : (Host, 0);
    }
}
