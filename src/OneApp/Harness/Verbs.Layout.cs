using System.Globalization;
using System.Text;
using System.Text.Json;
using OneRender.Layout;
using OneRender.Style;
using RecursiveAI.OneHtml;

namespace OneApp.Harness;

// Verbs for finding a layout bug from outside the app: the boxes of an element, its computed style, where in the sources it came from, and a
// scan for elements whose content spills out of them, that overlap a sibling or that leave the window.
internal sealed partial class Verbs
{
    private static readonly string[] BoxProperties = ["display", "position", "overflow-x", "overflow-y", "box-sizing"];

    private Verb LayoutVerb => new("layout",
        "The boxes of the elements matching 'selector' (CSS px, window coordinates): border box, padding box, content box, the border, padding and margin widths, scroll size against client size (overflow), display/position/overflow, and the component and template line the element came from. Use it to see why an element is the size or place it is.",
        Schema(Props(SelectorProp, Prop("limit", "integer", "Most matches to describe (default 10, at most 100).", ",\"minimum\":1,\"maximum\":100")), "\"selector\""),
        false,
        a =>
        {
            var selector = a.RequiredString("selector");
            var limit = a.Int("limit", 1, 100) ?? 10;
            var all = FindAll(selector);
            if (all.Count == 0)
            {
                throw new HarnessException("no_match", $"No element matches '{selector}'.");
            }

            var sources = new SourceMap(this);
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteNumber("count", all.Count);
            w.WriteStartArray("matches");
            for (var i = 0; i < all.Count && i < limit; i++)
            {
                WriteLayout(w, all[i], sources);
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb ComputedStyleVerb => new("computed_style",
        "The computed values (what getComputedStyle returns: used px for width, height, padding and margin) of the named CSS properties for the first match of 'selector'. Longhand property names, lower case, for example width, margin-top, flex-grow, background-color. A property the engine does not compute comes back null.",
        Schema(Props(SelectorProp, IndexProp, "\"properties\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"minItems\":1,\"maxItems\":200,\"description\":\"Longhand property names.\"}"), "\"selector\",\"properties\""),
        false,
        a =>
        {
            var selector = a.RequiredString("selector");
            var index = a.Int("index", 0, int.MaxValue) ?? 0;
            var names = a.StringList("properties") ?? throw HarnessException.Invalid("'computed_style' needs 'properties' (an array of CSS property names).");
            var el = Find(selector, index, out _);
            _ = Page.Layout;
            var (styled, fragment) = Boxes(el);
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteString("element", Describe(el));
            w.WriteStartObject("values");
            foreach (var name in names)
            {
                w.WritePropertyName(name);
                // The page's own resolved-value query answers as if no link were visited (Selectors 4 section 8.3); the cascade's value covers what it does not compute.
                var lower = name.ToLowerInvariant();
                var value = styled.IsValid ? Page.Layout.GetResolvedValue(styled, lower) ?? ComputedStyleSerializer.Get(styled, lower, fragment) : null;
                if (value is null)
                {
                    w.WriteNullValue();
                }
                else
                {
                    w.WriteStringValue(value);
                }
            }

            w.WriteEndObject();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb LayoutCheck => new("layout_check",
        "Scans the page (or the subtree of 'selector') for layout problems and lists them with the element, its box and where in the sources it came from. 'overflow': content wider or taller than its element's box, shown spilling out (overflow visible) or cut off (hidden, clip); scrolling boxes are listed with 'includeScrolling'. 'overlap': two siblings in normal flow whose boxes cross. 'outside': a box that leaves the window on the left, top or right (or the bottom when the page does not scroll). Empty 'findings' means none of these were found.",
        Schema(Props(SelectorProp, Prop("includeScrolling", "boolean", "Also report boxes that overflow into a scrollbar (overflow auto or scroll)."), Prop("limit", "integer", "Most findings (default 50, at most 500).", ",\"minimum\":1,\"maximum\":500"))),
        false,
        a =>
        {
            var selector = a.String("selector");
            var scrolling = a.Bool("includeScrolling") ?? false;
            var limit = a.Int("limit", 1, 500) ?? 50;
            var root = selector is null ? Page.Page.Document.Root.QuerySelector("body") : Find(selector, 0, out _);
            _ = Page.Layout;
            var sources = new SourceMap(this);
            var findings = new List<Finding>();
            Scan(root, scrolling, findings);
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteNumber("count", findings.Count);
            w.WriteBoolean("truncated", findings.Count > limit);
            w.WriteStartObject("viewport");
            w.WriteNumber("width", ViewportWidth);
            w.WriteNumber("height", ViewportHeight);
            w.WriteEndObject();
            w.WriteStartArray("findings");
            foreach (var f in findings.Take(limit))
            {
                w.WriteStartObject();
                w.WriteString("kind", f.Kind);
                w.WriteString("element", Describe(f.Element));
                w.WriteString("selector", PathOf(f.Element));
                w.WriteString("detail", f.Detail);
                WriteRect(w, "bounds", BoxOf(f.Element));
                if (f.Other is { IsNull: false } other)
                {
                    w.WriteString("other", Describe(other));
                    w.WriteString("otherSelector", PathOf(other));
                    WriteRect(w, "otherBounds", BoxOf(other));
                }

                WriteSource(w, f.Element, sources);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private sealed record Finding(string Kind, Node Element, string Detail, Node Other = default);

    private (OneRender.Tree.StyledNode Styled, Fragment Fragment) Boxes(Node el)
    {
        var page = Page.Page;
        var styled = page.Styled.FindBySource(el.Index);
        if (!styled.IsValid)
        {
            return (styled, default);
        }

        var box = page.Boxes.PrincipalBox(styled);
        return (styled, box.IsNull ? default : page.Fragments.FragmentOf(box));
    }

    private static void WriteRect(Utf8JsonWriter w, string name, OneRender.Layout.Rect? r)
    {
        w.WritePropertyName(name);
        if (r is not { } b)
        {
            w.WriteNullValue();
            return;
        }

        w.WriteStartObject();
        w.WriteNumber("x", Math.Round(b.X, 2));
        w.WriteNumber("y", Math.Round(b.Y, 2));
        w.WriteNumber("width", Math.Round(b.Width, 2));
        w.WriteNumber("height", Math.Round(b.Height, 2));
        w.WriteEndObject();
    }

    private static void WriteInsets(Utf8JsonWriter w, string name, double top, double right, double bottom, double left)
    {
        w.WriteStartObject(name);
        w.WriteNumber("top", Math.Round(top, 2));
        w.WriteNumber("right", Math.Round(right, 2));
        w.WriteNumber("bottom", Math.Round(bottom, 2));
        w.WriteNumber("left", Math.Round(left, 2));
        w.WriteEndObject();
    }

    private static double Px(string? value) =>
        value is not null && value.EndsWith("px", StringComparison.Ordinal) && double.TryParse(value.AsSpan(0, value.Length - 2), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;

    private void WriteLayout(Utf8JsonWriter w, Node el, SourceMap sources)
    {
        var q = Page.Layout;
        var (styled, fragment) = Boxes(el);
        w.WriteStartObject();
        w.WriteString("element", Describe(el));
        w.WriteString("selector", PathOf(el));
        var box = BoxOf(el);
        WriteRect(w, "borderBox", box);
        if (box is { } b && !fragment.IsNull)
        {
            var border = fragment.Border;
            var padding = fragment.Padding;
            WriteRect(w, "paddingBox", new OneRender.Layout.Rect(b.X + border.Left, b.Y + border.Top, Math.Max(0, b.Width - border.Left - border.Right), Math.Max(0, b.Height - border.Top - border.Bottom)));
            WriteRect(w, "contentBox", new OneRender.Layout.Rect(
                b.X + border.Left + padding.Left,
                b.Y + border.Top + padding.Top,
                Math.Max(0, b.Width - border.Horizontal - padding.Horizontal),
                Math.Max(0, b.Height - border.Vertical - padding.Vertical)));
            WriteInsets(w, "border", border.Top, border.Right, border.Bottom, border.Left);
            WriteInsets(w, "padding", padding.Top, padding.Right, padding.Bottom, padding.Left);
        }

        if (styled.IsValid)
        {
            string? Get(string p) => ComputedStyleSerializer.Get(styled, p, fragment);
            WriteInsets(w, "margin", Px(Get("margin-top")), Px(Get("margin-right")), Px(Get("margin-bottom")), Px(Get("margin-left")));
            foreach (var p in BoxProperties)
            {
                w.WriteString(p, Get(p));
            }
        }

        if (box is not null)
        {
            var sw = q.ScrollWidth(el);
            var sh = q.ScrollHeight(el);
            var cw = q.ClientWidth(el);
            var ch = q.ClientHeight(el);
            w.WriteStartObject("scroll");
            w.WriteNumber("width", sw);
            w.WriteNumber("height", sh);
            w.WriteNumber("clientWidth", cw);
            w.WriteNumber("clientHeight", ch);
            w.WriteBoolean("overflowsX", sw > cw);
            w.WriteBoolean("overflowsY", sh > ch);
            w.WriteNumber("left", q.ScrollLeft(el));
            w.WriteNumber("top", q.ScrollTop(el));
            w.WriteEndObject();
        }

        WriteSource(w, el, sources);
        w.WriteEndObject();
    }

    private void WriteSource(Utf8JsonWriter w, Node el, SourceMap sources)
    {
        var s = sources.Of(el);
        if (ExactSource(el) is { } exact)
        {
            s = new Source(s?.Component ?? Path.GetFileNameWithoutExtension(exact.File), exact.File, exact.Line, false, exact.Column);
        }

        if (s is null)
        {
            w.WriteNull("source");
            return;
        }

        w.WriteStartObject("source");
        w.WriteString("component", s.Component);
        if (s.File is not null)
        {
            w.WriteString("file", s.File);
            if (s.Line > 0)
            {
                w.WriteNumber("line", s.Line);
                if (s.Column > 0)
                {
                    w.WriteNumber("column", s.Column);
                }

                w.WriteBoolean("approximate", s.Approximate);
            }
        }

        w.WriteEndObject();
    }

    // A selector that finds the element again: ids where there are some, otherwise tag, classes and the position among its parent's element children.
    private static string PathOf(Node n)
    {
        var parts = new List<string>();
        for (var cur = n; !cur.IsNull && cur.Kind == NodeKind.Element && cur.LocalName != "html"; cur = cur.Parent)
        {
            if (cur.Id.Length > 0)
            {
                parts.Add("#" + cur.Id);
                break;
            }

            var position = 1;
            for (var s = cur.PreviousSibling; !s.IsNull; s = s.PreviousSibling)
            {
                if (s.Kind == NodeKind.Element)
                {
                    position++;
                }
            }

            parts.Add(cur.LocalName + ":nth-child(" + position.ToString(CultureInfo.InvariantCulture) + ")");
        }

        parts.Reverse();
        return string.Join(" > ", parts);
    }

    // Walks the subtree once; each element is judged against its own box and its in-flow siblings.
    private void Scan(Node root, bool scrolling, List<Finding> findings)
    {
        var q = Page.Layout;
        var rootScrolls = q.ScrollHeight(Page.Page.Document.Root) > ViewportHeight + 0.5;
        var visit = new Stack<Node>();
        visit.Push(root);
        while (visit.Count > 0 && findings.Count < 5000)
        {
            var el = visit.Pop();
            if (el.Kind != NodeKind.Element || el.LocalName is "script" or "style" or "head" or "template")
            {
                continue;
            }

            var box = BoxOf(el);
            var (styled, fragment) = Boxes(el);
            if (box is not { } b || !styled.IsValid)
            {
                continue;
            }

            string? Get(string p) => ComputedStyleSerializer.Get(styled, p, fragment);
            var kids = new List<Node>();
            for (var c = el.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.Kind == NodeKind.Element)
                {
                    kids.Add(c);
                }
            }

            // Overflow: scroll size against client size on the element itself.
            var ox = Get("overflow-x") ?? "visible";
            var oy = Get("overflow-y") ?? "visible";
            double spillX = q.ScrollWidth(el) - q.ClientWidth(el);
            double spillY = q.ScrollHeight(el) - q.ClientHeight(el);
            var scrolls = ox is "auto" or "scroll" || oy is "auto" or "scroll";
            var clips = ox is "hidden" or "clip" || oy is "hidden" or "clip";
            var display = Get("display");
            if ((spillX > 0 || spillY > 0) && el.LocalName is not ("html" or "body") && display != "inline")
            {
                // The engine's scroll size is not trusted where it measures end padding after a negative margin or a cell's vertical
                // alignment as overflow, so what an element holds is also measured from its descendants' boxes (see docs/harness.md,
                // "What layout_check does not report"). Text written straight into the element keeps the engine's figure.
                if (!HasOwnText(el) || display == "table-cell")
                {
                    var (gx, gy) = DescendantSpill(el, b, clips || scrolls, Get);
                    spillX = display == "table-cell" ? spillX : gx;
                    spillY = gy;
                }

                // A rule or a screen-reader-only box (an empty client box, or one pixel across) is not a container whose content went astray.
                if (q.ClientWidth(el) <= 1 || q.ClientHeight(el) <= 1)
                {
                    spillX = 0;
                    spillY = 0;
                }
            }

            if ((spillX > 0 || spillY > 0) && el.LocalName is not ("html" or "body") && display != "inline")
            {
                if (scrolls && !scrolling)
                {
                    // It has a scrollbar for this; not a bug unless asked.
                }
                else if (kids.Count > 0 || spillX > 1 || spillY > 1)
                {
                    var how = scrolls ? "scrolls" : clips ? "is cut off" : "spills out of the box";
                    var sb = new StringBuilder("content ");
                    sb.Append(how).Append(": ");
                    sb.Append("reaches ").Append(Math.Round(spillX, 1).ToString(CultureInfo.InvariantCulture)).Append(" px right and ").Append(Math.Round(spillY, 1).ToString(CultureInfo.InvariantCulture)).Append(" px below a client box of ").Append(q.ClientWidth(el)).Append('x').Append(q.ClientHeight(el));
                    sb.Append(" (overflow-x ").Append(ox).Append(", overflow-y ").Append(oy).Append(')');
                    findings.Add(new Finding("overflow", el, sb.ToString()));
                }
            }

            // Overlap: siblings in normal flow whose boxes cross by more than a pixel each way. An inline box that wraps is several line
            // fragments (CSS 2.1 section 9.4.2), and its bounding box also covers the space beside them, so fragments are compared, not bounding boxes.
            var fragments = new List<OneRender.Layout.Rect[]?>(kids.Count);
            foreach (var kid in kids)
            {
                fragments.Add(InFlow(kid) ? FragmentsOf(kid) : null);
            }

            for (var i = 0; i < kids.Count; i++)
            {
                if (fragments[i] is not { Length: > 0 } fa)
                {
                    continue;
                }

                for (var j = i + 1; j < kids.Count; j++)
                {
                    if (fragments[j] is not { Length: > 0 } fc)
                    {
                        continue;
                    }

                    var (w, h) = Crossing(fa, fc);
                    if (w > 1 && h > 1)
                    {
                        findings.Add(new Finding("overlap", kids[i], $"crosses its sibling by {w:0.#} x {h:0.#} px", kids[j]));
                    }
                }
            }

            // Outside: leaves the window to the left, the top or the right; the bottom only when the page does not scroll.
            if (el.LocalName is not ("html" or "body") && !InsideClip(el))
            {
                var edges = new List<string>();
                if (b.X < -0.5)
                {
                    edges.Add("left by " + (-b.X).ToString("0.#", CultureInfo.InvariantCulture));
                }

                if (b.Y < -0.5)
                {
                    edges.Add("top by " + (-b.Y).ToString("0.#", CultureInfo.InvariantCulture));
                }

                if (b.X + b.Width > ViewportWidth + 0.5)
                {
                    edges.Add("right by " + (b.X + b.Width - ViewportWidth).ToString("0.#", CultureInfo.InvariantCulture));
                }

                if (!rootScrolls && b.Y + b.Height > ViewportHeight + 0.5)
                {
                    edges.Add("bottom by " + (b.Y + b.Height - ViewportHeight).ToString("0.#", CultureInfo.InvariantCulture));
                }

                if (edges.Count > 0)
                {
                    findings.Add(new Finding("outside", el, "leaves the window: " + string.Join(", ", edges) + " px (window " + ViewportWidth.ToString("0.#", CultureInfo.InvariantCulture) + " x " + ViewportHeight.ToString("0.#", CultureInfo.InvariantCulture) + ")"));
                }
            }

            for (var i = kids.Count - 1; i >= 0; i--)
            {
                visit.Push(kids[i]);
            }
        }
    }

    private static bool HasOwnText(Node el)
    {
        for (var c = el.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Text && !string.IsNullOrWhiteSpace(c.Data.ToString()))
            {
                return true;
            }
        }

        return false;
    }


    /// <summary>
    /// How far the boxes of an element's descendants reach past its padding box (right, bottom), in CSS px. A descendant that clips
    /// is counted by its own box and not entered. Out-of-flow (absolute) descendants count only when the element itself clips: on a
    /// box that does not, they are positioned on purpose (labels, badges, popups) and are not its content.
    /// </summary>
    private (double X, double Y) DescendantSpill(Node el, OneRender.Layout.Rect b, bool clips, Func<string, string?> get)
    {
        var right = b.X + b.Width - Px(get("border-right-width"));
        var bottom = b.Y + b.Height - Px(get("border-bottom-width"));
        double reachX = 0, reachY = 0;
        var stack = new Stack<(Node N, bool Positioned)>();
        for (var c = el.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            stack.Push((c, false));
        }

        while (stack.Count > 0)
        {
            var (n, positioned) = stack.Pop();
            if (n.Kind != NodeKind.Element || n.LocalName is "script" or "style" or "template")
            {
                continue;
            }

            var (styled, fragment) = Boxes(n);
            if (!styled.IsValid)
            {
                continue;
            }

            string? Get(string p) => ComputedStyleSerializer.Get(styled, p, fragment);
            var position = Get("position");
            if (Get("display") == "none" || position == "fixed")
            {
                continue;
            }

            var isOut = positioned || position == "absolute";
            if (BoxOf(n) is { } r && (clips || !isOut))
            {
                reachX = Math.Max(reachX, r.X + r.Width - right);
                reachY = Math.Max(reachY, r.Y + r.Height - bottom);
            }

            if ((Get("overflow-x") ?? "visible") != "visible" || (Get("overflow-y") ?? "visible") != "visible")
            {
                continue;
            }

            for (var c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                stack.Push((c, isOut));
            }
        }

        return (reachX > 0.5 ? reachX : 0, reachY > 0.5 ? reachY : 0);
    }

    // The boxes an element occupies: one for a block, one per line for an inline that wraps. Empty when it has no box.
    private OneRender.Layout.Rect[] FragmentsOf(Node n)
    {
        var buffer = new OneRender.Layout.Rect[64];
        var count = Page.Layout.GetClientRects(n, buffer);
        var list = new List<OneRender.Layout.Rect>(count);
        for (var i = 0; i < Math.Min(count, buffer.Length); i++)
        {
            if (buffer[i].Width > 0 && buffer[i].Height > 0)
            {
                list.Add(buffer[i]);
            }
        }

        return list.Count > 0 ? [.. list] : BoxOf(n) is { } b ? [b] : [];
    }

    // Where a person would aim at an element: the middle of the first line box that a point of it can be hit at. An inline that wraps has a bounding
    // box spanning its lines, whose middle can sit on the paragraph around it, so the bounding box is only the fallback.
    private (double X, double Y)? AimPoint(Node n)
    {
        foreach (var f in FragmentsOf(n))
        {
            var x = f.X + (f.Width / 2);
            var y = f.Y + (f.Height / 2);
            var hit = Page.ElementFromPoint(x, y);
            if (!hit.IsNull && (hit == n || n.Contains(hit)))
            {
                return (x, y);
            }
        }

        return BoxOf(n) is { } b ? (b.X + (b.Width / 2), b.Y + (b.Height / 2)) : null;
    }

    // The largest crossing of any fragment of one element with any fragment of the other.
    private static (double W, double H) Crossing(OneRender.Layout.Rect[] a, OneRender.Layout.Rect[] c)
    {
        double bestW = 0, bestH = 0;
        foreach (var x in a)
        {
            foreach (var y in c)
            {
                var w = Math.Min(x.X + x.Width, y.X + y.Width) - Math.Max(x.X, y.X);
                var h = Math.Min(x.Y + x.Height, y.Y + y.Height) - Math.Max(x.Y, y.Y);
                if (w > 1 && h > 1 && w * h > bestW * bestH)
                {
                    (bestW, bestH) = (w, h);
                }
            }
        }

        return (bestW, bestH);
    }

    private bool InFlow(Node n)
    {
        var (styled, fragment) = Boxes(n);
        return styled.IsValid && ComputedStyleSerializer.Get(styled, "position", fragment) is not ("absolute" or "fixed") && ComputedStyleSerializer.Get(styled, "display", fragment) != "none";
    }

    // An ancestor that clips (overflow other than visible) decides what shows of this box; the ancestor itself is judged instead.
    private bool InsideClip(Node n)
    {
        for (var p = n.Parent; !p.IsNull && p.Kind == NodeKind.Element && p.LocalName is not ("html" or "body"); p = p.Parent)
        {
            var (styled, fragment) = Boxes(p);
            if (styled.IsValid && (ComputedStyleSerializer.Get(styled, "overflow-x", fragment) ?? "visible") != "visible")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Which component and template line an element came from, found from the scope attribute its stylesheet rules are keyed on.</summary>
    private sealed class SourceMap
    {
        private readonly Dictionary<string, string> _components = new(StringComparer.Ordinal);
        private readonly string? _projectDir;
        private readonly Dictionary<string, string[]?> _templates = new(StringComparer.Ordinal);

        public SourceMap(Verbs verbs)
        {
            var project = AppContext.GetData("OneApp.Source.Project") as string;
            _projectDir = project is null ? null : Path.GetDirectoryName(project);
            foreach (var window in verbs._host.Windows)
            {
                if (window.IsClosed || window.Screen.Components is not { } host)
                {
                    continue;
                }

                var stack = new Stack<OneUI.Components.Component>(host.Context.Roots);
                while (stack.Count > 0)
                {
                    var c = stack.Pop();
                    var type = c.GetType();
                    _components[ScopeAttribute(type.FullName ?? type.Name)] = c.ComponentName;
                    foreach (var child in c.Children)
                    {
                        stack.Push(child);
                    }
                }
            }
        }

        // The markup compiler's scope key: FNV-1a over the type's full name.
        private static string ScopeAttribute(string fullName)
        {
            var h = 2166136261u;
            foreach (var ch in fullName.Replace('+', '.'))
            {
                h = (h ^ ch) * 16777619u;
            }

            return "data-oui-" + h.ToString("x8", CultureInfo.InvariantCulture);
        }

        public Source? Of(Node el)
        {
            string? scope = null;
            foreach (var a in el.Attributes)
            {
                if (a.QualifiedName.StartsWith("data-oui-", StringComparison.Ordinal))
                {
                    scope = a.QualifiedName;
                    break;
                }
            }

            if (scope is null || !_components.TryGetValue(scope, out var name))
            {
                return null;
            }

            var file = FindTemplate(name);
            if (file is null)
            {
                return new Source(name, null, 0, false);
            }

            var lines = _templates.TryGetValue(file, out var cached) ? cached : _templates[file] = ReadLines(file);
            var (line, exact) = lines is null ? (0, false) : Locate(lines, el);
            return new Source(name, file, line, !exact);
        }

        private string? FindTemplate(string component)
        {
            if (_projectDir is null)
            {
                return null;
            }

            try
            {
                foreach (var f in Directory.EnumerateFiles(_projectDir, component + ".html", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(_projectDir, f);
                    if (!relative.StartsWith("obj", StringComparison.Ordinal) && !relative.StartsWith("bin", StringComparison.Ordinal))
                    {
                        return f;
                    }
                }
            }
            catch (IOException)
            {
            }

            return null;
        }

        private static string[]? ReadLines(string file)
        {
            try
            {
                return File.ReadAllLines(file);
            }
            catch (IOException)
            {
                return null;
            }
        }

        // The first opening tag of the element's kind whose id and static classes fit the element, in the template. Exact only when one tag does.
        private static (int Line, bool Exact) Locate(string[] lines, Node el)
        {
            var tag = "<" + el.LocalName;
            var classes = el.ClassName.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
            var found = new List<int>();
            for (var i = 0; i < lines.Length; i++)
            {
                var at = lines[i].IndexOf(tag, StringComparison.Ordinal);
                if (at < 0 || at + tag.Length < lines[i].Length && char.IsLetterOrDigit(lines[i][at + tag.Length]))
                {
                    continue;
                }

                var sb = new StringBuilder();
                for (var j = i; j < lines.Length && j < i + 12; j++)
                {
                    sb.Append(lines[j]).Append(' ');
                    if (lines[j].Contains('>'))
                    {
                        break;
                    }
                }

                var text = sb.ToString();
                if (el.Id.Length > 0 && text.Contains("id=\"" + el.Id + "\"", StringComparison.Ordinal))
                {
                    found.Add(i + 1);
                    continue;
                }

                var m = System.Text.RegularExpressions.Regex.Match(text, "(?<![\\w:-])class=\"([^\"{]*)\"");
                var own = m.Success ? m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) : [];
                if (own.All(classes.Contains) && (el.Id.Length == 0 || !text.Contains(" id=\"", StringComparison.Ordinal)))
                {
                    found.Add(i + 1);
                }
            }

            return found.Count == 0 ? (0, false) : (found[0], found.Count == 1);
        }
    }

    private sealed record Source(string Component, string? File, int Line, bool Approximate, int Column = 0);

    // The template position the build recorded for the element's node (development builds), exact where the text search is not.
    private OneUI.Components.SourceLocation? ExactSource(Node el)
    {
        if (W.Screen.Components is not { } host)
        {
            return null;
        }

        try
        {
            var id = host.NodeIdOf(Page.MutableNodeOf(el));
            return id != 0 && host.Context.TryGetSource(id, out var at) ? at : null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}
