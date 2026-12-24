using System.Text.Json;
using OneApp.Accessibility;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Accessibility;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml;

namespace OneApp.Harness;

internal sealed partial class Verbs
{
    private Verb Query => new("query",
        "Finds elements by CSS selector. Returns the match count and, for the first 'limit' matches, tag, id, classes, text (a text control's value), attributes, bounds (CSS px), visible, hittable, focused, hovered, active, disabled, value and checked.",
        Schema(Props(SelectorProp, Prop("limit", "integer", "Most matches to describe (default 20, at most 200).", ",\"minimum\":0,\"maximum\":200"),
            Prop("hovered", "boolean", "Keep only the element under the pointer, wherever it is in document order (with selector * it tells whether the pointer is over the page at all).")), "\"selector\""),
        false,
        a =>
        {
            var selector = a.RequiredString("selector");
            var limit = a.Int("limit", 0, 200) ?? 20;
            var all = FindAll(selector);
            if (a.Bool("hovered") ?? false)
            {
                var under = Page.HoveredElement;
                all = all.FindAll(n => n == under);
            }

            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteNumber("count", all.Count);
            w.WriteStartArray("matches");
            for (var i = 0; i < all.Count && i < limit; i++)
            {
                WriteElement(w, all[i], full: true);
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb PageText => new("page_text",
        "The text of the page (or of the first element matching 'selector') as a person reads it: text controls give their value, whitespace is collapsed.",
        Schema(SelectorProp),
        false,
        a =>
        {
            var selector = a.String("selector");
            var root = selector is null ? Page.Page.Document.Root.QuerySelector("body") : Find(selector, 0, out _);
            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteString("text", root.IsNull ? string.Empty : TextOf(root));
            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb Windows => new("windows",
        "The app's windows: id, title, size in window pixels, scale, focus and state.",
        Schema(string.Empty),
        false,
        a =>
        {
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteString("backend", _host.Platform.Backend.ToString());
            w.WriteStartArray("windows");
            foreach (var win in _host.Platform.Windows)
            {
                WriteWindow(w, win);
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private void WriteWindow(Utf8JsonWriter w, OnePlatform.Window win)
    {
        w.WriteStartObject();
        w.WriteNumber("id", win.Id);
        w.WriteString("title", win.Title);
        w.WriteNumber("width", win.Width);
        w.WriteNumber("height", win.Height);
        w.WriteNumber("x", win.X);
        w.WriteNumber("y", win.Y);
        w.WriteNumber("scale", win.Scale);
        w.WriteBoolean("focused", win.IsFocused);
        w.WriteBoolean("minimized", win.IsMinimized);
        w.WriteBoolean("maximized", win.IsMaximized);
        w.WriteBoolean("fullscreen", win.IsFullscreen);
        w.WriteBoolean("closed", win.IsClosed);
        w.WriteBoolean("keepAbove", (_host.FindWindow(win.Id)?.KeepAbove) ?? win.KeepAbove);
        w.WriteString("role", win.Role.ToString().ToLowerInvariant());
        if (win.Parent is { } parent)
        {
            w.WriteNumber("parent", parent.Id);
        }

        w.WriteEndObject();
    }

    private Verb Status => new("status",
        "How the app is doing: process id, backend, whether a GPU is used, frames presented, how often the page was laid out again, whether an animation runs, the accessibility bridge's state, the viewport and the focused element. Two calls with no input between them show whether the app draws while idle.",
        Schema(string.Empty),
        false,
        a =>
        {
            var page = Page;
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteNumber("pid", Environment.ProcessId);
            w.WriteString("backend", _host.Platform.Backend.ToString());
            var presenter = W.Presenter;
            w.WriteBoolean("gpu", presenter.Kind == PresenterKind.Gpu);
            w.WriteString("presenter", presenter.Kind.ToString().ToLowerInvariant());
            if (presenter.Reason != PresenterReason.None)
            {
                w.WriteString("presenterReason", presenter.Reason.ToString());
                if (presenter.Detail is not null)
                {
                    w.WriteString("presenterDetail", presenter.Detail);
                    w.WriteString("gpuUnavailable", presenter.Detail);
                }
            }

            w.WriteNumber("presentedFrames", W.PresentedFrames);
            w.WriteNumber("pageCreations", W.PageCreations);
            var ally = _host.AccessibilityStatus;
            w.WriteStartObject("accessibility");
            w.WriteString("state", ally.State.ToString().ToLowerInvariant());
            if (ally.Reason != AccessibilityReason.None)
            {
                w.WriteString("reason", ally.Reason.ToString());
                w.WriteString("detail", ally.Detail);
            }

            var work = _host.AccessibilityWork;
            w.WriteNumber("patches", work.Patches);
            w.WriteNumber("rebuilds", work.Rebuilds);
            w.WriteNumber("objectsBuilt", work.ObjectsBuilt);
            if (work.Reason.Length > 0)
            {
                w.WriteString("lastRebuild", work.Reason);
            }

            w.WriteEndObject();
            w.WriteBoolean("animating", page.IsAnimating);
            w.WriteStartObject("viewport");
            w.WriteNumber("width", ViewportWidth);
            w.WriteNumber("height", ViewportHeight);
            w.WriteNumber("scale", Scale);
            w.WriteEndObject();
            w.WritePropertyName("focused");
            if (page.FocusedElement.IsNull)
            {
                w.WriteNullValue();
            }
            else
            {
                WriteElement(w, page.FocusedElement, full: false);
            }

            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb Accessibility => new("a11y",
        "The accessibility tree of the page (OneHtml's, from WAI-ARIA, HTML-AAM and AccName): roles, names, descriptions and states (including posinset and setsize, and the authored rowindex, rowcount, colindex and colcount), nested. Ignored nodes are left out unless 'includeIgnored'. 'focused' marks the element that has focus; 'tabbable' the ones Tab reaches.",
        Schema(Props(
            "\"selector\":{\"type\":\"string\",\"description\":\"Start at the first element matching this selector (default the document).\"}",
            Prop("includeIgnored", "boolean", "Also list nodes the tree marks as ignored."),
            Prop("maxDepth", "integer", "Deepest level to list (default 64).", ",\"minimum\":1,\"maximum\":256"))),
        false,
        a =>
        {
            var selector = a.String("selector");
            var includeIgnored = a.Bool("includeIgnored") ?? false;
            var maxDepth = a.Int("maxDepth", 1, 256) ?? 64;
            var page = Page;
            var doc = page.Page.Document;
            _axPanels.Clear();
            _axStyles = DocumentStyles.Create(doc, StyleContext.Default.WithMedia(page.StyleContext.Media)); // the page's own context, so media queries answer for the window as laid out
            var tree = AccessibilityTree.Build(doc, _axStyles);
            var start = tree.Root;
            if (selector is not null)
            {
                start = tree.Find(Find(selector, 0, out _)) ?? throw new HarnessException("no_match", $"'{selector}' has no node in the accessibility tree.");
            }

            using var o = new JsonOut();
            WriteAx(o.Writer, start, page.FocusedElement, includeIgnored, 0, maxDepth, default, start == tree.Root ? ModalScope.Find(tree, page) : null);
            return new VerbResult(o.Finish());
        });

    // A child with its scroll parts beside it: the marker group and buttons ahead of it first, the rest after it, as a browser's tree has them.
    private void WriteAxBeside(Utf8JsonWriter w, AxNode child, Node focused, bool includeIgnored, int depth, int maxDepth, Node parent, AxNode? modal = null)
    {
        var parts = ScrollPartsOf(child);
        WriteScrollParts(w, parts, true);
        WriteAx(w, child, focused, includeIgnored, depth, maxDepth, parent, modal);
        WriteScrollParts(w, parts, false);
    }

    // An ignored node is not shown itself, but what is under it still is, in its place.
    private void WriteAx(Utf8JsonWriter w, AxNode node, Node focused, bool includeIgnored, int depth, int maxDepth, Node parent, AxNode? modal = null)
    {
        if (node.Kind == AxNodeKind.Element && _axPanels.TryGetValue(node.DomNode, out var panel) && panel.Hidden)
        {
            return;
        }

        if (node.IsIgnored && !includeIgnored)
        {
            foreach (var child in node.Children)
            {
                WriteAxBeside(w, child, focused, includeIgnored, depth, maxDepth, parent, modal);
            }

            return;
        }

        w.WriteStartObject();
        w.WriteString("role", node.Kind == AxNodeKind.Text ? "text" : node.Kind == AxNodeKind.Element && _axPanels.TryGetValue(node.DomNode, out var asPanel) ? asPanel.Role : node.Role);
        w.WriteString("name", NameNow(node, parent));
        if (!node.Description.IsEmpty)
        {
            w.WriteString("description", node.Description.Value);
        }

        if (node.Kind == AxNodeKind.Element)
        {
            w.WriteString("element", Describe(node.DomNode));
            if (node.IsIgnored)
            {
                w.WriteBoolean("ignored", true);
            }

            if (node.DomNode == focused)
            {
                w.WriteBoolean("focused", true);
            }

            if (node.Focus.IsTabbable)
            {
                w.WriteBoolean("tabbable", true);
            }
            else if (node.Focus.IsFocusable)
            {
                w.WriteBoolean("focusable", true);
            }

            // What the person changed lives in the page's state, not in the attributes the tree is built from.
            var type = node.DomNode.LocalName == "input" ? node.DomNode.GetAttribute("type")?.Trim().ToLowerInvariant() : null;
            double? range = type == "range" ? Page.GetRangeValue(node.DomNode) : null;
            WriteAxStates(w, node.States, range?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? (IsTextControl(node.DomNode) ? AccessibleValueOf(node.DomNode) : null), OneApp.Accessibility.PopoverInvokers.ShowingTarget(Page, node.DomNode),
                type is "checkbox" or "radio" && node.States.Checked != AxTristate.Mixed ? Page.IsChecked(node.DomNode) : null,
                range);
            WriteGridFacts(w, node.DomNode);
        }

        IReadOnlyList<AxNode> kids = modal is not null && node.Parent is null ? [modal] : node.Children; // the open modal dialog hides what is outside it (aria-modal)
        if (depth + 1 < maxDepth && kids.Count > 0)
        {
            w.WriteStartArray("children");
            foreach (var child in kids)
            {
                WriteAxBeside(w, child, focused, includeIgnored, depth + 1, maxDepth, node.Kind == AxNodeKind.Element ? node.DomNode : parent);
            }

            w.WriteEndArray();
        }

        w.WriteEndObject();
    }

    // The styles the tree being written was built over, to tell which elements can have scroll parts.
    private DocumentStyles? _axStyles;

    // The elements tabs-mode markers scroll to: the tabpanel a browser gives the current origin, and the origins it leaves out of the tree.
    private readonly Dictionary<Node, (string Role, bool Hidden)> _axPanels = [];

    // The scroll buttons and markers of an element, which the document's tree does not have: boxes beside the element, listed as a browser's tree does
    // (beside the element, as its siblings: the group and buttons ahead of it, the group after it for scroll-marker-group: after).
    private (IReadOnlyList<ScrollControlInfo> Infos, bool Tabs)? ScrollPartsOf(AxNode node)
    {
        if (node.Kind != AxNodeKind.Element || _axStyles is not { } styles || !ScrollParts.IsCandidate(styles, node.DomNode))
        {
            return null;
        }

        var infos = Page.GetScrollControls(node.DomNode);
        foreach (var info in infos)
        {
            if (info.Kind == ScrollControlKind.Marker && info.ElementRole is not null && !info.Element.IsNull)
            {
                _axPanels[info.Element] = (info.ElementRole, info.ElementHidden);
            }
        }

        return infos.Count == 0 ? null : (infos, ScrollParts.IsTabs(styles, node.DomNode));
    }

    private static void WriteScrollParts(Utf8JsonWriter w, (IReadOnlyList<ScrollControlInfo> Infos, bool Tabs)? parts, bool ahead)
    {
        if (parts is not var (infos, tabs))
        {
            return;
        }

        var groupFirst = infos[0].Kind != ScrollControlKind.Button;
        for (var i = 0; i < infos.Count; i++)
        {
            var info = infos[i];
            var before = info.Kind == ScrollControlKind.Button || groupFirst;
            if (info.Kind == ScrollControlKind.Marker || before != ahead)
            {
                continue;
            }

            w.WriteStartObject();
            WritePart(w, info, tabs);
            if (info.Kind == ScrollControlKind.MarkerGroup)
            {
                w.WriteStartArray("children");
                for (var m = i + 1; m < infos.Count && infos[m].Kind == ScrollControlKind.Marker; m++)
                {
                    w.WriteStartObject();
                    WritePart(w, infos[m], tabs);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
        }
    }

    private static void WritePart(Utf8JsonWriter w, ScrollControlInfo info, bool tabs)
    {
        w.WriteString("role", info.Role);
        w.WriteString("name", info.Name);
        if (info.Focused)
        {
            w.WriteBoolean("focused", true);
        }

        if (info.Kind != ScrollControlKind.MarkerGroup)
        {
            if (info.Disabled)
            {
                w.WriteBoolean("disabled", true);
            }
            else
            {
                w.WriteBoolean("tabbable", true);
            }
        }

        if (info.Role == "tab" && info.Current)
        {
            w.WriteBoolean("selected", true);
        }
    }

    // The page keeps the text a listener set beside its document, so the tree built from the document still has the text the page was
    // made with. Where an element holds one text node, the current text replaces it (and a name taken from that text).
    private string NameNow(AxNode node, Node parent)
    {
        var name = node.Name.Value;
        var el = node.Kind == AxNodeKind.Text ? parent : node.DomNode;
        if (el.IsNull || IsTextControl(el) || el.FirstChild.IsNull || !el.FirstChild.NextSibling.IsNull)
        {
            return name;
        }

        var stale = Collapse(el.TextContent ?? string.Empty);
        var live = Collapse(Page.GetTextContent(el));
        return stale != live && (node.Kind == AxNodeKind.Text || name == stale) ? live : name;
    }

    // What an assistive technology may read from a text field: a password field gives one bullet for each character, never its text.
    private string AccessibleValueOf(Node field)
    {
        var value = Page.GetValue(field);
        return field.LocalName == "input" && string.Equals(field.GetAttribute("type")?.Trim(), "password", StringComparison.OrdinalIgnoreCase)
            ? new string('\u2022', value.Length)
            : value;
    }

    // Grid and table position as the author stated it (WAI-ARIA 1.2 aria-rowindex, aria-rowcount, aria-colindex, aria-colcount): the tree
    // does not carry these yet, and a list that shows only a window of its rows is judged by them. Anything that is not an integer is left out.
    private static readonly (string Attribute, string Name)[] GridFacts =
    [
        ("aria-rowindex", "rowindex"), ("aria-rowcount", "rowcount"), ("aria-colindex", "colindex"), ("aria-colcount", "colcount"),
    ];

    private static void WriteGridFacts(Utf8JsonWriter w, Node element)
    {
        foreach (var (attribute, name) in GridFacts)
        {
            if (element.GetAttribute(attribute) is { } text && int.TryParse(text.Trim(), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var n))
            {
                w.WriteNumber(name, n);
            }
        }
    }

    private static void WriteAxStates(Utf8JsonWriter w, AxStates s, string? liveValue, bool? invokerExpanded = null, bool? liveChecked = null, double? liveNumber = null)
    {
        if (s.Disabled)
        {
            w.WriteBoolean("disabled", true);
        }

        if (s.Required)
        {
            w.WriteBoolean("required", true);
        }

        if (s.ReadOnly)
        {
            w.WriteBoolean("readOnly", true);
        }

        if (s.Busy)
        {
            w.WriteBoolean("busy", true);
        }

        if (s.Modal)
        {
            w.WriteBoolean("modal", true);
        }

        if ((invokerExpanded ?? s.Expanded) is { } e)
        {
            w.WriteBoolean("expanded", e);
        }

        if (s.Selected is { } sel)
        {
            w.WriteBoolean("selected", sel);
        }

        if ((liveChecked is { } ticked ? ticked ? AxTristate.True : AxTristate.False : s.Checked) is { } c)
        {
            w.WriteString("checked", c.ToString().ToLowerInvariant());
        }

        if (s.Pressed is { } p)
        {
            w.WriteString("pressed", p.ToString().ToLowerInvariant());
        }

        if (s.Level is { } level)
        {
            w.WriteNumber("level", level);
        }

        if (s.PosInSet is { } posInSet)
        {
            w.WriteNumber("posinset", posInSet);
        }

        if (s.SetSize is { } setSize)
        {
            w.WriteNumber("setsize", setSize);
        }

        if (s.Invalid is { } invalid)
        {
            w.WriteString("invalid", invalid);
        }

        var current = liveValue ?? s.Value;
        if (current is not null)
        {
            w.WriteString("value", current);
        }

        if (s.ValueText is { } text)
        {
            w.WriteString("valueText", text);
        }

        if ((liveNumber ?? s.ValueNow) is { } now)
        {
            w.WriteNumber("valueNow", now);
        }
    }
}
