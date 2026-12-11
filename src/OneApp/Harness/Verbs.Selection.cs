using System.Text.Json;
using OnePlatform;
using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp.Harness;

// Reading and setting the page's text selection, the clipboard, and pointer drags: what a person does to select and copy text.
internal sealed partial class Verbs
{
    private const string EndProps =
        "\"toSelector\":{\"type\":\"string\",\"description\":\"CSS selector of the element to drag to; the pointer ends just inside its right edge, at the middle of its height.\"},"
        + "\"toIndex\":{\"type\":\"integer\",\"minimum\":0,\"description\":\"Which match of toSelector (default 0).\"},"
        + "\"toX\":{\"type\":\"number\",\"description\":\"End x in CSS px (use with toY instead of toSelector).\"},"
        + "\"toY\":{\"type\":\"number\",\"description\":\"End y in CSS px.\"}";

    private Verb Drag => new("drag",
        "Drags the pointer with the left button held: press at the start, move in steps, release at the end. The start is x, y or, with a selector, just inside the element's left edge at the middle of its height; the end is toX, toY or, with toSelector, just inside that element's right edge. Selects text when it starts on selectable text; the result carries the selected text.",
        Schema(Props(SelectorProp, IndexProp, PointProps, EndProps, Prop("steps", "integer", "How many pointer moves between the press and the release (default 8).", ",\"minimum\":1,\"maximum\":200"))), true,
        a =>
        {
            var steps = a.Int("steps", 1, 200) ?? 8;
            var (x0, y0, _) = DragEnd(a.String("selector"), a.Int("index", 0, int.MaxValue) ?? 0, a.Number("x"), a.Number("y"), left: true, "'drag' needs 'selector', or both 'x' and 'y', for where the drag starts.");
            var (x1, y1, _) = DragEnd(a.String("toSelector"), a.Int("toIndex", 0, int.MaxValue) ?? 0, a.Number("toX"), a.Number("toY"), left: false, "'drag' needs 'toSelector', or both 'toX' and 'toY', for where the drag ends.");
            MoveTo(x0, y0);
            var input = _host.Platform.Injector;
            input.PointerButton(W.Window.Id, MouseButton.Left, true);
            _host.Step(0);
            for (var i = 1; i <= steps; i++)
            {
                MoveTo(x0 + ((x1 - x0) * i / steps), y0 + ((y1 - y0) * i / steps));
            }

            input.PointerButton(W.Window.Id, MouseButton.Left, false);
            Settle();
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteStartObject("from");
            w.WriteNumber("x", Math.Round(x0, 2));
            w.WriteNumber("y", Math.Round(y0, 2));
            w.WriteEndObject();
            w.WriteStartObject("to");
            w.WriteNumber("x", Math.Round(x1, 2));
            w.WriteNumber("y", Math.Round(y1, 2));
            w.WriteEndObject();
            w.WriteString("selectedText", W.SelectedText);
            w.WriteString("cursor", CursorMapping.Keyword(W.Window.Cursor));
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private (double X, double Y, Node Element) DragEnd(string? selector, int index, double? x, double? y, bool left, string missing)
    {
        if (selector is not null)
        {
            if (x is not null || y is not null)
            {
                throw HarnessException.Invalid("Pass a selector or coordinates for an end of the drag, not both.");
            }

            var el = Find(selector, index, out _);
            ScrollIntoViewShown(el);
            var box = BoxOf(el) ?? throw new HarnessException("not_visible", $"'{selector}' has no box on the page (display:none, or not laid out).");
            return (left ? box.X + 2 : box.X + box.Width - 2, box.Y + (box.Height / 2), el);
        }

        if (x is null || y is null)
        {
            throw HarnessException.Invalid(missing);
        }

        return (x.Value, y.Value, Page.ElementFromPoint(x.Value, y.Value));
    }

    private Verb SelectionVerb => new("selection",
        "Reads or sets the page's text selection (the one a drag, double-click or triple-click makes; a text field's own selection is not it). action 'get' (default) returns the selected text as Ctrl+C would copy it, whether it is collapsed, and its anchor and focus. 'select' selects the contents of 'selector', or the 'occurrence'th (default 0) match of 'text' in the page or inside 'selector'. 'all' selects the page (Ctrl+A). 'clear' removes the selection. Every action returns what 'get' does afterwards.",
        Schema(Props(
            OneOf("action", "What to do (default get).", "get", "select", "all", "clear"),
            SelectorProp,
            IndexProp,
            Prop("text", "string", "Text to find and select; it must sit inside one text node."),
            Prop("occurrence", "integer", "Which match of 'text' (default 0).", ",\"minimum\":0"))), true,
        a =>
        {
            var action = a.Choice("action", "get", "select", "all", "clear") ?? "get";
            var page = Page;
            switch (action)
            {
                case "clear":
                    W.Screen.ClearSelection();
                    break;
                case "all":
                    W.Screen.SelectAllText();
                    break;
                case "select":
                    SelectBy(page, a);
                    break;
            }

            Settle();
            using var o = new JsonOut();
            var w = o.Writer;
            var s = page.DocumentSelection;
            w.WriteStartObject();
            w.WriteString("text", W.SelectedText);
            w.WriteBoolean("collapsed", s.IsCollapsed);
            w.WriteBoolean("backward", s.IsBackward);
            WritePoint(w, "anchor", s.AnchorNode, s.AnchorOffset);
            WritePoint(w, "focus", s.FocusNode, s.FocusOffset);
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private void SelectBy(InteractivePage page, HarnessArgs a)
    {
        var selector = a.String("selector");
        var text = a.String("text");
        var index = a.Int("index", 0, int.MaxValue) ?? 0;
        if (text is null)
        {
            if (selector is null)
            {
                throw HarnessException.Invalid("'selection' select needs 'selector' or 'text'.");
            }

            page.SelectAllChildren(Find(selector, index, out _));
            return;
        }

        if (text.Length == 0)
        {
            throw HarnessException.Invalid("'text' must not be empty.");
        }

        var scope = selector is null ? page.Page.Document.Root : Find(selector, index, out _);
        var wanted = a.Int("occurrence", 0, int.MaxValue) ?? 0;
        var seen = 0;
        for (var n = scope; !n.IsNull; n = NextWithin(n, scope))
        {
            if (n.Kind != NodeKind.Text)
            {
                continue;
            }

            var data = n.Data.ToString();
            for (var at = data.IndexOf(text, StringComparison.Ordinal); at >= 0; at = data.IndexOf(text, at + 1, StringComparison.Ordinal))
            {
                if (seen++ == wanted)
                {
                    page.SetBaseAndExtent(n, at, n, at + text.Length);
                    return;
                }
            }
        }

        throw new HarnessException("no_match", $"'{text}' was not found in one piece of text" + (seen > 0 ? $" ({seen} match(es); occurrence {wanted} is out of range)." : "."));
    }

    // The next node in tree order inside the scope's subtree.
    private static Node NextWithin(Node n, Node scope)
    {
        var child = n.FirstChild;
        if (!child.IsNull)
        {
            return child;
        }

        for (var x = n; !x.IsNull && !x.Equals(scope); x = x.Parent)
        {
            var sibling = x.NextSibling;
            if (!sibling.IsNull)
            {
                return sibling;
            }
        }

        return default;
    }

    private static void WritePoint(Utf8JsonWriter w, string name, Node node, int offset)
    {
        w.WritePropertyName(name);
        if (node.IsNull)
        {
            w.WriteNullValue();
            return;
        }

        w.WriteStartObject();
        w.WriteString("node", node.Kind == NodeKind.Text ? Describe(node.Parent) + " (text)" : node.Kind == NodeKind.Document ? "#document" : Describe(node));
        w.WriteNumber("offset", offset);
        w.WriteEndObject();
    }

    private Verb ClipboardVerb => new("clipboard",
        "Reads the system clipboard's text, HTML, files and picture (the run's own private clipboard when headless), after a copy for example. With 'set', 'setHtml', 'setFiles' and 'setImage' it first puts those on the clipboard together, to set up a paste. 'image' is {width, height, bytes} of the PNG on the clipboard, or null.",
        Schema(Props(Prop("set", "string", "Text to put on the clipboard before reading it."),
            Prop("setHtml", "string", "An HTML fragment to offer beside the text."),
            Prop("setFiles", "array", "Absolute paths of local files to offer, as a file manager's copy does.", ",\"items\":{\"type\":\"string\"}"),
            Prop("setImage", "string", "Absolute path of a PNG file to offer as the clipboard's picture."))), true,
        a =>
        {
            var clipboard = _host.Platform.Clipboard;
            var html = a.String("setHtml");
            var setFiles = a.StringList("setFiles");
            var imagePath = a.String("setImage");
            byte[]? image = null;
            if (imagePath is not null)
            {
                try
                {
                    image = File.ReadAllBytes(imagePath);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    throw new HarnessException("invalid_argument", $"'setImage' cannot be read: {e.Message}");
                }
            }

            if (html is not null || setFiles is { Count: > 0 } || image is not null)
            {
                if (!clipboard.Set(new OnePlatform.ClipboardContent { Text = a.String("set"), Html = html, Files = setFiles is { Count: > 0 } ? setFiles : null, ImagePng = image }))
                {
                    throw new HarnessException("unavailable", "The clipboard refused the content.");
                }
            }
            else if (a.String("set") is { } set && !clipboard.SetText(set))
            {
                throw new HarnessException("unavailable", "The clipboard refused the text.");
            }

            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteBoolean("available", clipboard.IsAvailable);
            o.Writer.WritePropertyName("text");
            if (clipboard.GetText() is { } text)
            {
                o.Writer.WriteStringValue(text);
            }
            else
            {
                o.Writer.WriteNullValue();
            }

            o.Writer.WritePropertyName("html");
            if (clipboard.IsAvailable && clipboard.GetHtml() is { } clipHtml)
            {
                o.Writer.WriteStringValue(clipHtml);
            }
            else
            {
                o.Writer.WriteNullValue();
            }

            o.Writer.WriteStartArray("files");
            foreach (var file in (clipboard.IsAvailable ? clipboard.GetFiles() : null) ?? [])
            {
                o.Writer.WriteStringValue(file);
            }

            o.Writer.WriteEndArray();
            o.Writer.WritePropertyName("image");
            if (clipboard.IsAvailable && clipboard.GetImage() is { Length: >= 24 } png)
            {
                // The PNG's IHDR holds the size: width and height are big-endian 32-bit numbers at bytes 16 and 20.
                o.Writer.WriteStartObject();
                o.Writer.WriteNumber("width", System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
                o.Writer.WriteNumber("height", System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
                o.Writer.WriteNumber("bytes", png.Length);
                o.Writer.WriteEndObject();
            }
            else
            {
                o.Writer.WriteNullValue();
            }

            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
