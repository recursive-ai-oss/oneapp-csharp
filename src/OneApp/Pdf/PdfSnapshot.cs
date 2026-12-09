using System.Text;
using System.Globalization;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Rendering;

/// <summary>
/// Writes the page's live document as HTML source for the PDF writer, the way it is now. A document's source is not enough: what a person typed into a
/// field, ticked or chose lives beside the attributes as form state (HTML 4.10.5.4 value and checkedness, 4.10.7 selectedness), so the writer puts
/// that state back into the markup (<c>value</c>, <c>checked</c>, <c>selected</c>, the text of a <c>textarea</c>). Everything else (styles, custom
/// properties on the root, <c>contenteditable</c> text) is already in the document.
/// </summary>
internal sealed class PdfSnapshot
{
    // A tree deeper than this is not a document a person reads; the rest of that branch is left out rather than overflowing the stack.
    private const int MaxDepth = 1000;

    private static readonly System.Buffers.SearchValues<char> NeedsEscape = System.Buffers.SearchValues.Create("&<>\"\u00A0");

    private readonly StringBuilder _sb = new();
    private readonly InteractivePage _page;
    private readonly HashSet<ulong> _grow;
    private readonly List<string> _notes = [];
    private string? _extraCss;

    private PdfSnapshot(InteractivePage page, HashSet<ulong> grow)
    {
        _page = page;
        _grow = grow;
    }

    /// <summary>Notes about what the snapshot left out.</summary>
    public IReadOnlyList<string> Notes => _notes;

    /// <summary>Serializes the document, or one element of it with the chain of ancestors it needs to be styled as it is on screen.</summary>
    /// <param name="page">The page that shows the document; it holds what people typed and chose.</param>
    /// <param name="document">The page's document.</param>
    /// <param name="root">The element to export, or the null node for the whole document.</param>
    /// <param name="grow">Elements that clip their content on screen (a scrolling box, a fixed-height box) and must show all of it on paper.</param>
    /// <param name="notes">Receives what was left out.</param>
    /// <param name="extraCss">Styles written after the page's own, or null.</param>
    public static string Write(InteractivePage page, MutableDocument document, MutableNode root, HashSet<ulong> grow, List<string> notes, string? extraCss = null)
    {
        var writer = new PdfSnapshot(page, grow) { _extraCss = extraCss };
        var docEl = document.DocumentElement;
        if (docEl.IsNull)
        {
            return "<!DOCTYPE html><html><body></body></html>";
        }

        writer._sb.Append("<!DOCTYPE html>");
        if (root.IsNull || root.Equals(docEl))
        {
            writer.Node(docEl, 0, false);
        }
        else
        {
            writer.Subtree(docEl, root);
        }

        notes.AddRange(writer._notes);
        return writer._sb.ToString();
    }

    // The document element and its head as they are, then the ancestors of the element as bare boxes (their classes and attributes decide which
    // rules reach the element and what it inherits, but their own box would only add padding and width the page does not have), then the element.
    private void Subtree(MutableNode docEl, MutableNode root)
    {
        var chain = new List<MutableNode>();
        for (var a = root.Parent; !a.IsNull && !a.Equals(docEl); a = a.Parent)
        {
            if (a.Kind != RecursiveAI.OneHtml.NodeKind.Element)
            {
                _notes.Add("the element is not inside the page's document element");
                return;
            }

            chain.Add(a);
        }

        chain.Reverse();
        Open(docEl, extra: null);
        foreach (var child in docEl.Children)
        {
            if (child.Kind == RecursiveAI.OneHtml.NodeKind.Element && child.LocalName == "head")
            {
                Node(child, 1, false);
            }
        }

        for (var i = 0; i < chain.Count; i++)
        {
            // The body keeps its own box (the page's margin, background and text colour); only the boxes between it and the element are bare.
            Open(chain[i], extra: chain[i].LocalName == "body" && i == 0 ? null : " data-oneapp-pdf-ancestor");
        }

        Node(root, 2, false);
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            _sb.Append("</").Append(chain[i].LocalName).Append('>');
        }

        _sb.Append("</").Append(docEl.LocalName).Append('>');
    }

    private void Node(MutableNode node, int depth, bool inPre)
    {
        if (depth > MaxDepth)
        {
            _notes.Add("an element nested more than " + MaxDepth + " levels deep was left out");
            return;
        }

        switch (node.Kind)
        {
            case RecursiveAI.OneHtml.NodeKind.Text:
                Text(node.Data, inPre && node.PreviousSibling.IsNull);
                return;
            case RecursiveAI.OneHtml.NodeKind.Element:
                break;
            default:
                return;
        }

        var html = node.Namespace == ElementNamespace.Html;
        var name = node.LocalName;
        if (html && name is "script" or "template" or "noscript")
        {
            // Scripts never show; a template's content is not part of the page; noscript content is only shown without scripting.
            return;
        }

        if (html && name == "textarea")
        {
            OpenFormControl(node);
            var value = TextValue(node);
            _sb.Append(value.StartsWith('\n') ? "\n\n" : "").Append(Escape(value, attribute: false)).Append("</textarea>");
            return;
        }

        OpenFormControl(node);
        if (html && IsVoid(name))
        {
            return;
        }

        var raw = html && name is "style" or "xmp" or "iframe" or "noembed" or "noframes" or "plaintext";
        var pre = html && name is "pre" or "listing";
        foreach (var child in node.Children)
        {
            if (raw)
            {
                if (child.Kind == RecursiveAI.OneHtml.NodeKind.Text)
                {
                    _sb.Append(child.Data);
                }
            }
            else
            {
                Node(child, depth + 1, pre);
            }
        }

        if (html && name == "head")
        {
            _sb.Append(PaperRules);
            if (!string.IsNullOrEmpty(_extraCss))
            {
                // A style element ends at the first </style, so one inside the text is made harmless.
                _sb.Append("<style>").Append(_extraCss.Replace("</style", "<\\/style", StringComparison.OrdinalIgnoreCase)).Append("</style>");
            }
        }

        _sb.Append("</").Append(name).Append('>');
    }

    // Written last in the head so these win over the page's own rules: boxes that scroll on screen show all their content, and the ancestors of an
    // exported element are bare (they style it and let it inherit, but add no box of their own).
    private const string PaperRules = "<style>"
        + "[data-oneapp-pdf-grow]{height:auto!important;max-height:none!important;overflow:visible!important}"
        + "[data-oneapp-pdf-ancestor]{display:block!important;position:static!important;float:none!important;margin:0!important;padding:0!important;border:0!important;"
        + "width:auto!important;height:auto!important;min-width:0!important;min-height:0!important;max-width:none!important;max-height:none!important;overflow:visible!important;"
        + "transform:none!important;box-shadow:none!important;background:none!important}"
        + "</style>";

    // The start tag, with form state written into it.
    private void OpenFormControl(MutableNode node)
    {
        if (node.Namespace != ElementNamespace.Html)
        {
            Open(node, null);
            return;
        }

        switch (node.LocalName)
        {
            case "input":
                var type = (node.GetAttribute("type") ?? "text").Trim().ToLowerInvariant();
                if (type is "checkbox" or "radio")
                {
                    Open(node, IsChecked(node) ? " checked" : null, skip: "checked");
                }
                else if (type is "hidden" or "file" or "image" or "button" or "submit" or "reset")
                {
                    Open(node, null);
                }
                else
                {
                    Open(node, " value=\"" + Escape(InputValue(node, type), attribute: true) + "\"", skip: "value");
                }

                break;
            case "option":
                Open(node, IsSelected(node) ? " selected" : null, skip: "selected");
                break;
            default:
                Open(node, null);
                break;
        }
    }

    // What people typed and chose is held by the page (its text editors, its checkedness and selectedness), and the document's own copy can lag behind it,
    // so the page is asked first. A node the page has no box for yet (just added) falls back to the document's value.
    private string TextValue(MutableNode node)
    {
        var n = _page.NodeOf(node);
        return n.IsNull ? node.Value : _page.GetValue(n);
    }

    private string InputValue(MutableNode node, string type)
    {
        var n = _page.NodeOf(node);
        if (n.IsNull)
        {
            return node.Value;
        }

        return type switch
        {
            "text" or "search" or "tel" or "url" or "email" or "password" or "number" => _page.GetValue(n),
            "range" => _page.GetRangeValue(n).ToString("R", CultureInfo.InvariantCulture),
            _ => node.Value,
        };
    }

    private bool IsChecked(MutableNode node)
    {
        var n = _page.NodeOf(node);
        return n.IsNull ? node.Checked : _page.IsChecked(n);
    }

    private bool IsSelected(MutableNode node)
    {
        var n = _page.NodeOf(node);
        return n.IsNull ? node.Checked : _page.IsOptionSelected(n);
    }

    private void Open(MutableNode node, string? extra, string? skip = null)
    {
        _sb.Append('<').Append(node.LocalName);
        foreach (var attr in node.Attributes)
        {
            var local = attr.LocalName;
            if (attr.Namespace == AttributeNamespace.None && skip is not null && string.Equals(local, skip, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _sb.Append(' ');
            var prefix = attr.Prefix;
            if (!string.IsNullOrEmpty(prefix))
            {
                _sb.Append(prefix).Append(':');
            }
            else if (attr.Namespace == AttributeNamespace.XLink)
            {
                _sb.Append("xlink:");
            }
            else if (attr.Namespace == AttributeNamespace.Xml)
            {
                _sb.Append("xml:");
            }

            _sb.Append(local).Append("=\"").Append(Escape(attr.Value, attribute: true)).Append('"');
        }

        if (extra is not null)
        {
            _sb.Append(extra);
        }

        if (_grow.Contains(node.Key))
        {
            _sb.Append(" data-oneapp-pdf-grow");
        }

        _sb.Append('>');
    }

    private void Text(string data, bool afterPre)
    {
        if (afterPre && data.StartsWith('\n'))
        {
            // The parser drops the first line feed after <pre>, so one that is content needs another in front of it.
            _sb.Append('\n');
        }

        _sb.Append(Escape(data, attribute: false));
    }

    private static string Escape(string text, bool attribute)
    {
        if (text.AsSpan().IndexOfAny(NeedsEscape) < 0)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            switch (c)
            {
                case '&':
                    sb.Append("&amp;");
                    break;
                case '\u00A0':
                    sb.Append("&nbsp;");
                    break;
                case '<' when !attribute:
                    sb.Append("&lt;");
                    break;
                case '>' when !attribute:
                    sb.Append("&gt;");
                    break;
                case '"' when attribute:
                    sb.Append("&quot;");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        return sb.ToString();
    }

    private static bool IsVoid(string name) => name is "area" or "base" or "br" or "col" or "embed" or "hr" or "img" or "input" or "link" or "meta" or "source" or "track" or "wbr";
}
