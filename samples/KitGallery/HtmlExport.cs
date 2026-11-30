using System.Text;
using OneUI.Components.Reference;

namespace OneApp.Kit.Gallery;

/// <summary>Writes a reference document as a standalone HTML page, so a browser can show what the kit produced. Form values become attributes.</summary>
public static class HtmlExport
{
    /// <summary>Serializes the document and its style sheets.</summary>
    /// <param name="doc">The document.</param>
    /// <param name="dark">Whether to emit the page on a dark canvas.</param>
    /// <param name="extraHead">Markup placed in the head, after the style sheets (fonts, for instance).</param>
    /// <returns>The page.</returns>
    public static string ToPage(ReferenceDocument doc, bool dark, string extraHead = "")
    {
        var sb = new StringBuilder("<!doctype html><html><head><meta charset=\"utf-8\"><title>gallery</title>");
        sb.Append("<style>html,body{margin:0}body{background:").Append(dark ? "#0a0a0a" : "#fff").Append("}</style>");
        foreach ((string _, string css) in doc.StyleSheets)
        {
            sb.Append("<style>").Append(css).Append("</style>");
        }

        sb.Append(extraHead).Append("</head><body>");
        foreach (DomNode child in doc.Root.Children)
        {
            Write(sb, child);
        }

        return sb.Append("</body></html>").ToString();
    }

    private static void Write(StringBuilder sb, DomNode n)
    {
        if (n.Tag is null)
        {
            sb.Append(Escape(n.Text ?? ""));
            return;
        }

        sb.Append('<').Append(n.Tag);
        if (n.Classes.Count > 0)
        {
            sb.Append(" class=\"").Append(Escape(string.Join(' ', n.Classes))).Append('"');
        }

        foreach (KeyValuePair<string, string> a in n.Attributes)
        {
            sb.Append(' ').Append(a.Key).Append("=\"").Append(Escape(a.Value)).Append('"');
        }

        if (n.Style.Count > 0)
        {
            sb.Append(" style=\"").Append(Escape(string.Join("; ", n.Style.Select(s => s.Key + ": " + s.Value)))).Append('"');
        }

        string? value = n.GetProperty("value");
        if (value is not null && n.Tag == "input")
        {
            sb.Append(" value=\"").Append(Escape(value)).Append('"');
        }

        if (n.GetProperty("checked") == "true")
        {
            sb.Append(" checked");
        }

        sb.Append('>');
        if (n.Tag is "input" or "img" or "br" or "hr")
        {
            return;
        }

        if (value is not null && n.Tag == "textarea")
        {
            sb.Append(Escape(value));
        }

        foreach (DomNode c in n.Children)
        {
            Write(sb, c);
        }

        sb.Append("</").Append(n.Tag).Append('>');
    }

    private static string Escape(string s) => s.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
}
