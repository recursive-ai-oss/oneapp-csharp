using System.Globalization;
using System.Text;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Accessibility;

namespace OneApp.Accessibility;

// The parts of the picture that relate objects to each other (relations, tables, selection containers, text with links) and describe them
// (text attributes, live regions). They are worked out once the whole tree exists, because each one points at objects elsewhere in it.
internal sealed partial class AtspiSnapshot
{
    private const int MaxCells = 1_000_000;

    // A cell's colspan or rowspan from the markup attribute, or the ARIA one; a missing or malformed value is a span of one. The span is passed on as written: the platform clamps it as HTML does, and the AT-SPI grid cuts it to the rows the table has and stops placing past MaxCells.
    private static int Span(InteractivePage page, Node dom, string attribute, string aria)
    {
        foreach (var name in new[] { attribute, aria })
        {
            if (!dom.IsNull && page.GetAttribute(dom, name) is { } v && int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0)
            {
                return n;
            }
        }

        return 1;
    }

    // A span written 0 covers the rest of the row group (HTML rowspan, ARIA aria-rowspan); a positive span in the first attribute that has one wins.
    private static bool SpanToEnd(InteractivePage page, Node dom, string attribute, string aria)
    {
        foreach (var name in new[] { attribute, aria })
        {
            if (!dom.IsNull && page.GetAttribute(dom, name) is { } v && int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            {
                return n == 0;
            }
        }

        return false;
    }

    // WAI-ARIA 1.2 live regions: aria-live, with the implicit values of alert (assertive) and status and log (polite); aria-atomic, whose
    // default is true for alert and status; aria-relevant; aria-busy.
    private static void SetLive(AtspiNode n, AxNode ax, Context c)
    {
        var dom = ax.DomNode;
        var st = ax.States;
        string? live = dom.IsNull ? st.Live : c.Page.GetAttribute(dom, "aria-live") ?? st.Live;
        n.Live = live switch
        {
            "assertive" => 2,
            "polite" => 1,
            "off" => 0,
            _ => ax.Role switch { "alert" => 2, "status" or "log" => 1, _ => 0 },
        };
        var atomic = dom.IsNull ? st.Atomic : c.Page.GetAttribute(dom, "aria-atomic") is { } a ? a == "true" : st.Atomic;
        n.Atomic = atomic ?? ax.Role is "alert" or "status";
        n.LiveBusy = st.Busy;
        n.Relevant = (dom.IsNull ? st.Relevant : c.Page.GetAttribute(dom, "aria-relevant") ?? st.Relevant) is { Length: > 0 } r ? r : "additions text";
    }

    // The text attribute names and values of the AT-SPI text interface (family-name, size in points, weight, style, underline, strikethrough,
    // fg-color and bg-color as "r,g,b" in 0-65535, justification, direction), from the element's computed style.
    private static Dictionary<string, string> Attributes(Context c, Node el)
    {
        var style = c.Styles.GetStyle(el);
        var a = new Dictionary<string, string>(StringComparer.Ordinal);
        var family = style.GetComputedValue("font-family").Split(',')[0].Trim().Trim('"', '\'');
        if (family.Length > 0)
        {
            a["family-name"] = family;
        }

        a["size"] = (style.FontSizePx * 0.75).ToString("0.##", CultureInfo.InvariantCulture);
        a["weight"] = ((int)Math.Round(style.FontWeight)).ToString(CultureInfo.InvariantCulture);
        var fs = style.GetComputedValue("font-style");
        a["style"] = fs.StartsWith("italic", StringComparison.Ordinal) ? "italic" : fs.StartsWith("oblique", StringComparison.Ordinal) ? "oblique" : "normal";
        var (under, strike) = Decorations(c, el);
        a["underline"] = under ? "single" : "none";
        a["strikethrough"] = strike ? "true" : "false";
        a["fg-color"] = Color(style.Color);
        var bg = style.BackgroundColor;
        if (bg.ToSrgb().A > 0)
        {
            a["bg-color"] = Color(bg);
        }

        a["justification"] = style.GetComputedValue("text-align") switch
        {
            "right" or "end" => "right",
            "center" => "center",
            "justify" => "fill",
            _ => "left",
        };
        a["direction"] = style.GetComputedValue("direction") == "rtl" ? "rtl" : "ltr";
        return a;
    }

    // Text decoration is drawn across inline descendants, so an inline element inside an underlined one is underlined too.
    private static (bool Underline, bool Strike) Decorations(Context c, Node el)
    {
        var (u, s) = (false, false);
        for (var i = 0; i < 16 && !el.IsNull; i++)
        {
            var st = c.Styles.GetStyle(el);
            var line = st.GetComputedValue("text-decoration-line");
            u |= line.Contains("underline", StringComparison.Ordinal);
            s |= line.Contains("line-through", StringComparison.Ordinal);
            if (!st.GetComputedValue("display").StartsWith("inline", StringComparison.Ordinal))
            {
                break;
            }

            el = el.Parent;
        }

        return (u, s);
    }

    private static string Color(RecursiveAI.OneHtml.Css.CssColor color)
    {
        var (r, g, b, _) = color.ToRgba8();
        return string.Create(CultureInfo.InvariantCulture, $"{r * 257},{g * 257},{b * 257}");
    }

    private void Finish()
    {
        if (!Extras)
        {
            // What a platform's accessibility service reads is on the objects themselves; grids, selection, links and relations serve AT-SPI.
            return;
        }

        BuildRelations();
        foreach (var n in _order)
        {
            if (n.AriaRole is "table" or "grid" or "treegrid" && n.Role == Atspi.Table)
            {
                BuildGrid(n);
            }
        }

        foreach (var n in _order)
        {
            if (SelectionItems(n, 1).Count > 0)
            {
                n.Interfaces |= AtspiInterfaces.Selection;
            }

            ComposeLinks(n);
        }
    }

    // What Finish works out over the picture, for the objects of one subtree made after it, as a lazy holder's child is: relations, grids, selection and
    // links. Objects further down that are not made yet get theirs when they are.
    private void DeriveSubtree(AtspiNode root)
    {
        var nodes = new List<AtspiNode>();
        var stack = new Stack<AtspiNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            nodes.Add(n);
            foreach (var c in n.Lazy is { } lazy ? lazy.Made() : n.Children)
            {
                stack.Push(c);
            }
        }

        BuildRelations();

        // Objects that name an element that has an object now are told of it: until then they were left with the nearest object that holds it.
        foreach (var n in nodes)
        {
            if (n.Window is { } w && !n.Source.IsNull && _relationTargets.TryGetValue((w, n.Source.Key), out var namers))
            {
                foreach (var namer in namers.ToArray())
                {
                    if (Windows.TryGetValue(w, out var ws) && AxFor(ws, namer) is { } nax)
                    {
                        ClearRelations(namer);
                        DeriveRelations(namer, nax);
                    }
                }
            }
        }

        foreach (var n in nodes)
        {
            if (IsTableNode(n))
            {
                BuildGrid(n);
            }
        }

        // Cells of a table that finds its cells as they are asked for take their place from the page.
        foreach (var n in nodes)
        {
            if (IsCell(n))
            {
                MarkLiveCell(n);
            }

            if (SelectionItems(n, 1).Count > 0)
            {
                n.Interfaces |= AtspiInterfaces.Selection;
            }
        }

        foreach (var n in nodes.AsEnumerable().Reverse())
        {
            ComposeLinks(n);
        }
    }

    // A cell under a table with a lazy grid says which table it is in and takes its row and column from the page.
    private static void MarkLiveCell(AtspiNode cell)
    {
        if (NearestTable(cell.Parent) is { Grid: AtspiLazyGrid } table)
        {
            cell.TableNode = table;
            cell.LivePlace = true;
            cell.Interfaces |= AtspiInterfaces.TableCell;
        }
    }

    // Whether a table's rows are not all made, so its grid cannot be put together from them.
    private static bool HasLazyRows(AtspiNode from, int depth)
    {
        if (from.Lazy is not null)
        {
            return true;
        }

        if (depth >= 6)
        {
            return false;
        }

        foreach (var c in from.Children)
        {
            if (c.AriaRole != "row" && !IsCell(c) && c.Role != Atspi.Table && c.Role != Atspi.Static && HasLazyRows(c, depth + 1))
            {
                return true;
            }
        }

        return false;
    }

    // ---- Relations (Core-AAM 1.2: aria-labelledby, aria-describedby, aria-controls, aria-details, aria-errormessage, aria-flowto) ----

    private AtspiNode? Resolve(AtspiNode from, Node el)
    {
        // A target the tree leaves out (a hidden wrapper, a generic) is stood for by the nearest object that holds it.
        for (var i = 0; i < 32 && !el.IsNull && from.Window is { } w; i++, el = el.Parent)
        {
            if (_byDom.TryGetValue((w, SourceKey(w, el)), out var n))
            {
                return n;
            }
        }

        return null;
    }

    private static void Relate(AtspiNode n, uint type, AtspiNode target)
    {
        if (n == target)
        {
            return;
        }

        if (!n.Relations.TryGetValue(type, out var list))
        {
            n.Relations[type] = list = [];
        }

        if (!list.Contains(target))
        {
            list.Add(target);
        }
    }

    // How many of the objects in _related have had their relations worked out.
    private int _relatedDone;

    private void BuildRelations()
    {
        // By place, and counted before each is worked out: working one out can make objects, and those add to the list and work theirs out.
        while (_relatedDone < _related.Count)
        {
            var (n, ax) = _related[_relatedDone++];
            DeriveRelations(n, ax);
        }
    }

    // The forward relation types and the type each one is seen as from the other end.
    private static uint? BackOf(uint forward) => forward switch
    {
        Atspi.LabelledBy => Atspi.LabelFor,
        Atspi.DescribedBy => Atspi.DescriptionFor,
        Atspi.ControllerFor => Atspi.ControlledBy,
        Atspi.Details => Atspi.DetailsFor,
        Atspi.ErrorMessage => Atspi.ErrorFor,
        Atspi.FlowsTo => Atspi.FlowsFrom,
        _ => null,
    };

    private void DeriveRelations(AtspiNode n, AxNode ax)
    {
        var seen = new HashSet<AxRelationKind>();
        foreach (var r in ax.Relations)
        {
            (uint Forward, uint Back)? pair = r.Kind switch
            {
                AxRelationKind.LabelledBy => (Atspi.LabelledBy, Atspi.LabelFor),
                AxRelationKind.DescribedBy => (Atspi.DescribedBy, Atspi.DescriptionFor),
                AxRelationKind.Controls => (Atspi.ControllerFor, Atspi.ControlledBy),
                AxRelationKind.Details => (Atspi.Details, Atspi.DetailsFor),
                AxRelationKind.ErrorMessage => (Atspi.ErrorMessage, Atspi.ErrorFor),
                AxRelationKind.FlowTo => (Atspi.FlowsTo, Atspi.FlowsFrom),
                _ => null,
            };
            if (pair is not { } p)
            {
                continue;
            }

            seen.Add(r.Kind);
            foreach (var el in r.Elements)
            {
                Link(n, p, el);
            }
        }

        // A native label (<label for>, a wrapping label) and aria-labelledby both name the control by an element; say so even when the
        // tree gives the name without listing a relation.
        if (!seen.Contains(AxRelationKind.LabelledBy) && ax.Name.Source is AxTextSource.LabelledBy or AxTextSource.NativeLabelElement)
        {
            foreach (var el in ax.Name.RelatedElements)
            {
                Link(n, (Atspi.LabelledBy, Atspi.LabelFor), el);
            }
        }

        if (!seen.Contains(AxRelationKind.DescribedBy) && ax.Description.Source == AxTextSource.DescribedBy)
        {
            foreach (var el in ax.Description.RelatedElements)
            {
                Link(n, (Atspi.DescribedBy, Atspi.DescriptionFor), el);
            }
        }
    }

    // Takes back what an object's own relations made: its entries and the entries at the other end. Objects that name it keep theirs.
    private void ClearRelations(AtspiNode n)
    {
        foreach (var type in n.Relations.Keys.ToArray())
        {
            if (BackOf(type) is not { } back)
            {
                continue;
            }

            foreach (var t in n.Relations[type])
            {
                if (t.Relations.TryGetValue(back, out var list))
                {
                    list.Remove(n);
                    if (list.Count == 0)
                    {
                        t.Relations.Remove(back);
                    }
                }
            }

            n.Relations.Remove(type);
        }

        if (n.RelationTargetKeys is { } keys && n.Window is { } w)
        {
            foreach (var k in keys)
            {
                if (_relationTargets.TryGetValue((w, k), out var set))
                {
                    set.Remove(n);
                    if (set.Count == 0)
                    {
                        _relationTargets.Remove((w, k));
                    }
                }
            }
        }

        n.RelationTargetKeys = null;
    }

    private void Link(AtspiNode n, (uint Forward, uint Back) pair, Node el)
    {
        // The element an object names is noted, so that a target that appears later, or a different object that comes to stand for it, is found again.
        if (n.Window is { } w)
        {
            var key = SourceKey(w, el);
            (n.RelationTargetKeys ??= []).Add(key);
            if (!_relationTargets.TryGetValue((w, key), out var set))
            {
                _relationTargets[(w, key)] = set = [];
            }

            set.Add(n);
        }

        // An element in a holder whose children are not made gets its object now, so that it is the target and not the holder around it.
        if (_atspi && _lazyHolders > 0 && n.Window is { } lw)
        {
            MakeFor(lw, el);
        }

        if (Resolve(n, el) is { } target && target != n)
        {
            Relate(n, pair.Forward, target);
            Relate(target, pair.Back, n);
        }
    }

    // ---- Selection (Core-AAM: listbox, tablist, tree, grid and menu containers) ----

    /// <summary>The children of a selection container that can be selected, in tree order; empty when the object is not such a container.</summary>
    internal static List<AtspiNode> SelectionItems(AtspiNode container, int limit = int.MaxValue, bool madeOnly = false)
    {
        var items = new List<AtspiNode>();
        var kinds = container.AriaRole switch
        {
            "listbox" => "option",
            "tablist" => "tab",
            "tree" => "treeitem",
            "grid" or "treegrid" => "row",
            "menu" or "menubar" => "menuitem menuitemcheckbox menuitemradio",
            _ => null,
        };
        if (kinds is not null)
        {
            Collect(container, kinds, container.AriaRole is "tree", items, 0, limit, madeOnly);
        }

        return items;
    }

    private static void Collect(AtspiNode from, string kinds, bool into, List<AtspiNode> items, int depth, int limit, bool madeOnly)
    {
        // By place, so that a lazy holder makes the children a short look needs and no more (or none: the ones made already).
        var kids = madeOnly && from.Lazy is { } lazy ? lazy.Made().ToList() : null;
        for (var i = 0; i < (kids?.Count ?? from.ChildCount); i++)
        {
            if (items.Count >= limit)
            {
                return;
            }

            if ((kids is null ? from.ChildAt(i) : kids[i]) is not { } c)
            {
                continue;
            }

            var hit = Array.IndexOf(kinds.Split(' '), c.AriaRole) >= 0;
            if (hit)
            {
                items.Add(c);
            }

            if ((!hit || into) && depth < 12 && c.AriaRole is not ("listbox" or "tablist" or "tree" or "grid" or "menu"))
            {
                Collect(c, kinds, into, items, depth + 1, limit, madeOnly);
            }
        }
    }

    internal static string SelectedIds(AtspiNode container) =>
        string.Join(',', SelectionItems(container, int.MaxValue, true).Where(i => IsSelected(container, i)).Select(i => i.Id));

    /// <summary>Whether an item of a container counts as selected: <c>aria-selected</c>, or for a menu the item that has focus.</summary>
    internal static bool IsSelected(AtspiNode container, AtspiNode item) =>
        container.AriaRole is "menu" or "menubar" ? item.Has(Atspi.Focused) : item.Has(Atspi.Selected);

    // ---- Tables (HTML-AAM table, WAI-ARIA table, grid, treegrid) ----

    private static bool IsCell(AtspiNode n) => n.AriaRole is "cell" or "gridcell" or "columnheader" or "rowheader";

    internal static bool IsCellNode(AtspiNode n) => IsCell(n);

    // The cells that are made now under a table with a lazy grid.
    private static void MarkTableCells(AtspiNode from, int depth)
    {
        for (var i = 0; i < from.ChildCount; i++)
        {
            if (from.Lazy is not null)
            {
                foreach (var made in from.Lazy.Made())
                {
                    MarkTableCells(made, depth + 1);
                }

                return;
            }

            var c = from.ChildAt(i)!;
            if (IsCell(c))
            {
                MarkLiveCell(c);
            }
            else if (depth < 6 && c.Role != Atspi.Table && c.Role != Atspi.Static)
            {
                MarkTableCells(c, depth + 1);
            }
        }
    }

    private static void CollectRows(AtspiNode from, List<AtspiNode> rows, int depth)
    {
        foreach (var c in from.Children)
        {
            if (c.AriaRole == "row")
            {
                rows.Add(c);
            }
            else if (depth < 6 && !IsCell(c) && c.Role != Atspi.Table && c.Role != Atspi.Static)
            {
                CollectRows(c, rows, depth + 1);
            }
        }
    }

    private static void CollectCells(AtspiNode from, List<AtspiNode> cells, int depth)
    {
        foreach (var c in from.Children)
        {
            if (IsCell(c))
            {
                cells.Add(c);
            }
            else if (depth < 3 && c.Role == Atspi.Section)
            {
                CollectCells(c, cells, depth + 1);
            }
        }
    }

    private static void BuildGrid(AtspiNode table)
    {
        if (HasLazyRows(table, 0) && table.TreeRowCount > 0)
        {
            // The rows are found as they are asked for, from the places the page gives them.
            table.Grid = new AtspiLazyGrid(table);
            table.Interfaces |= AtspiInterfaces.Table;
            table.Caption = table.Lazy is null ? table.Children.FirstOrDefault(c => c.Role == Atspi.Caption) : null;
            MarkTableCells(table, 0);
            return;
        }

        var rows = new List<AtspiNode>();
        CollectRows(table, rows, 0);
        var placed = new Dictionary<(int, int), AtspiNode>();
        var columns = 0;
        var total = 0L;
        for (var r = 0; r < rows.Count; r++)
        {
            var cells = new List<AtspiNode>();
            CollectCells(rows[r], cells, 0);
            var col = 0;
            foreach (var cell in cells)
            {
                while (placed.ContainsKey((r, col)))
                {
                    col++;
                }

                cell.RowSpan = Math.Min(cell.RowSpan, rows.Count - r);
                total += (long)cell.RowSpan * cell.ColumnSpan;
                if (total > MaxCells)
                {
                    return;
                }

                cell.Row = r;
                cell.Column = col;
                cell.TableNode = table;
                cell.Interfaces |= AtspiInterfaces.TableCell;
                for (var dr = 0; dr < cell.RowSpan; dr++)
                {
                    for (var dc = 0; dc < cell.ColumnSpan; dc++)
                    {
                        placed[(r + dr, col + dc)] = cell;
                    }
                }

                col += cell.ColumnSpan;
                columns = Math.Max(columns, col);
            }
        }

        var grid = new AtspiGrid { Rows = rows.Count, Columns = columns, Cells = new AtspiNode?[rows.Count, columns] };
        grid.RowNodes.AddRange(rows);
        foreach (var ((r, c), cell) in placed)
        {
            if (r < rows.Count && c < columns)
            {
                grid.Cells[r, c] = cell;
            }
        }

        table.Grid = grid;
        table.Interfaces |= AtspiInterfaces.Table;
        table.Caption = table.Children.FirstOrDefault(c => c.Role == Atspi.Caption);
    }

    // ---- Editing hosts (contenteditable): the text and caret of the document itself ----

    private static bool IsHost(InteractivePage page, AtspiNode n, Node dom)
    {
        var live = n.Source.IsNull ? dom : page.NodeOf(n.Source);
        return !live.IsNull && page.GetEditingHost(live) == live;
    }

    private static void AddEditingHost(AtspiNode n, Node dom, AxStates st, Context c)
    {
        var host = EditableHost.Read(dom);
        n.IsEditingHost = true;
        n.Text = host.Text;
        n.Interfaces |= AtspiInterfaces.Text | AtspiInterfaces.EditableText;
        n.States |= Atspi.Bit(Atspi.Editable) | Atspi.Bit(Atspi.SelectableText) | Atspi.Bit(Atspi.Focusable);
        n.States |= Atspi.Bit(st.Multiline || host.Text.Contains('\n') ? Atspi.MultiLine : Atspi.SingleLine);
        if (st.ReadOnly)
        {
            n.Interfaces &= ~AtspiInterfaces.EditableText;
            n.States &= ~Atspi.Bit(Atspi.Editable);
        }

        var sel = c.Page.DocumentSelection;
        var focus = host.OffsetOf(sel.FocusNode, sel.FocusOffset);
        var anchor = host.OffsetOf(sel.AnchorNode, sel.AnchorOffset);
        if (focus >= 0 && anchor >= 0)
        {
            n.Caret = focus;
            n.SelectionStart = Math.Min(anchor, focus);
            n.SelectionEnd = Math.Max(anchor, focus);
        }
        else
        {
            n.Caret = host.Text.Length;
            n.SelectionStart = n.SelectionEnd = n.Caret;
        }

        // One run per stretch of text with the same look; the line breaks between blocks go with the run before them, so every offset has one.
        var runs = new List<AtspiTextRun>();
        var cache = new Dictionary<int, Dictionary<string, string>>();
        foreach (var (text, start, end) in host.TextSpans())
        {
            var el = text.Parent;
            if (!cache.TryGetValue(el.Index, out var attrs))
            {
                cache[el.Index] = attrs = Attributes(c, el);
            }

            if (runs.Count > 0 && Same(runs[^1].Attributes, attrs))
            {
                runs[^1] = new AtspiTextRun(runs[^1].Start, end, attrs);
            }
            else
            {
                runs.Add(new AtspiTextRun(runs.Count == 0 ? 0 : runs[^1].End, end, attrs));
            }
        }

        if (runs.Count > 0 && runs[^1].End < host.Text.Length)
        {
            runs[^1] = new AtspiTextRun(runs[^1].Start, host.Text.Length, runs[^1].Attributes);
        }

        n.Runs = runs.Count > 0 ? runs : [new AtspiTextRun(0, host.Text.Length, Attributes(c, dom))];
    }

    private static bool Same(IReadOnlyDictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(e => b.TryGetValue(e.Key, out var v) && v == e.Value);

    // ---- Text with links (Hypertext): the text of a container is its pieces in order, a link standing as one U+FFFC placeholder ----

    // Works the text with links of an object out again after its children or their text changed: what an earlier composition made is taken back first.
    private static void Recompose(AtspiNode n)
    {
        if ((n.Interfaces & AtspiInterfaces.Hypertext) != 0)
        {
            n.Text = "";
            n.Runs = [];
            n.Interfaces &= ~(AtspiInterfaces.Text | AtspiInterfaces.Hypertext);
        }

        n.Links.Clear();
        ComposeLinks(n);
    }

    private static void ComposeLinks(AtspiNode n)
    {
        if (n.Lazy is not null || n.Role is Atspi.Link or Atspi.Static || n.IsTextControl || n.IsEditingHost || n.IsFrame || n.IsApplication || !n.Children.Any(c => c.Role == Atspi.Link)
            || !n.Children.Any(c => c.Role == Atspi.Static))
        {
            return;
        }

        var sb = new StringBuilder();
        var runs = new List<AtspiTextRun>();
        foreach (var c in n.Children)
        {
            var start = sb.Length;
            if (c.Role == Atspi.Static)
            {
                sb.Append(c.Text);
            }
            else
            {
                sb.Append('\uFFFC');
                if (c.Role == Atspi.Link)
                {
                    c.LinkStart = start;
                    n.Links.Add(c);
                }
            }

            runs.Add(new AtspiTextRun(start, sb.Length, c.DefaultAttributes));
        }

        n.Text = sb.ToString();
        n.Runs = runs;
        n.Interfaces |= AtspiInterfaces.Text | AtspiInterfaces.Hypertext;
    }

    // What a screen reader would say for this object's content: static text, and the names of objects that have no text inside.
    internal static string SpokenOf(AtspiNode n)
    {
        if (n.Role == Atspi.Static)
        {
            return n.Text;
        }

        if (n.IsTextControl)
        {
            return "";
        }

        var parts = n.Children.Select(c => c.Spoken).Where(s => s.Length > 0).ToList();
        if (parts.Count == 0 && n.Role != Atspi.Section && !n.IsApplication && !n.IsFrame)
        {
            return n.Name;
        }

        return string.Join(' ', parts);
    }
}
