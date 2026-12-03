using System.Text.Json;
using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp.HotReload;

/// <summary>
/// What a person had typed into the page's text fields, carried across a restart so an edit that needs a new build does not lose a half-written
/// form. Only text controls and the focused element are carried: the rest of a component's state is rebuilt by the new code.
/// </summary>
internal static class FormState
{
    // An element is found again by its id, or else by its position (the index among element children at each level, from the body).
    private static string KeyOf(Node n)
    {
        if (n.Id.Length > 0)
        {
            return "#" + n.Id;
        }

        var path = new List<int>();
        for (var cur = n; !cur.IsNull && cur.Kind == NodeKind.Element && cur.LocalName != "body"; cur = cur.Parent)
        {
            var i = 0;
            for (var s = cur.PreviousSibling; !s.IsNull; s = s.PreviousSibling)
            {
                if (s.Kind == NodeKind.Element)
                {
                    i++;
                }
            }

            path.Add(i);
        }

        path.Reverse();
        return "/" + string.Join('/', path);
    }

    private static Node Find(Node root, string key)
    {
        if (key.StartsWith('#'))
        {
            foreach (var n in root.QuerySelectorAll("input,textarea,button,select,a"))
            {
                if (n.Id == key[1..])
                {
                    return n;
                }
            }

            return default;
        }

        var cur = root.QuerySelector("body");
        foreach (var part in key.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, out var index))
            {
                return default;
            }

            var child = cur.FirstChild;
            for (var seen = -1; !child.IsNull; child = child.NextSibling)
            {
                if (child.Kind == NodeKind.Element && ++seen == index)
                {
                    break;
                }
            }

            cur = child;
            if (cur.IsNull)
            {
                return default;
            }
        }

        return cur;
    }

    /// <summary>Writes the page's typed text and focus to <paramref name="file"/>. Call on the UI thread.</summary>
    public static void Capture(InteractivePage page, string file)
    {
        using var stream = File.Create(file);
        using var w = new Utf8JsonWriter(stream);
        w.WriteStartObject();
        w.WriteStartArray("fields");
        foreach (var n in page.Page.Document.Root.QuerySelectorAll("input,textarea"))
        {
            var type = n.GetAttribute("type") ?? "text";
            if (n.LocalName == "input" && type is "checkbox" or "radio" or "button" or "submit" or "reset" or "file" or "hidden" or "image" or "range" or "color")
            {
                continue;
            }

            var value = page.GetValue(n);
            if (value.Length > 0)
            {
                w.WriteStartObject();
                w.WriteString("key", KeyOf(n));
                w.WriteString("value", value);
                w.WriteEndObject();
            }
        }

        w.WriteEndArray();
        if (!page.FocusedElement.IsNull)
        {
            w.WriteString("focus", KeyOf(page.FocusedElement));
        }

        w.WriteEndObject();
    }

    /// <summary>
    /// Types the saved text back into the new page's fields, as typing does, so a component that binds the field sees it. The last character
    /// goes through the edit path, which is what raises the <c>input</c> event.
    /// </summary>
    public static void Restore(InteractivePage page, string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var root = page.Page.Document.Root;
        if (doc.RootElement.TryGetProperty("fields", out var fields))
        {
            foreach (var f in fields.EnumerateArray())
            {
                var control = Find(root, f.GetProperty("key").GetString() ?? string.Empty);
                var value = f.GetProperty("value").GetString() ?? string.Empty;
                if (control.IsNull || control.LocalName is not ("input" or "textarea") || value.Length == 0)
                {
                    continue;
                }

                page.Focus(control, FocusReason.Script);
                page.SetValue(control, value[..^1]);
                page.InsertText(value[^1..]);
            }
        }

        if (doc.RootElement.TryGetProperty("focus", out var focus) && Find(page.Page.Document.Root, focus.GetString() ?? string.Empty) is { IsNull: false } target)
        {
            page.Focus(target, FocusReason.Script);
        }
        else
        {
            page.Blur();
        }
    }
}
