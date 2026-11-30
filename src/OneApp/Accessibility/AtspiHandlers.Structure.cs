using OnePlatform.DBus;

namespace OneApp.Accessibility;

// The AT-SPI2 interfaces that describe structure: Selection, Table, TableCell, Hypertext, Hyperlink and Image. Like the others they look
// their object up per call, and they check every index they are given: a client's number is never trusted.

internal static class StructureErrors
{
    public static DBusErrorException BadIndex(string what, int value) =>
        new("org.freedesktop.DBus.Error.InvalidArgs", "No " + what + " " + value.ToString(System.Globalization.CultureInfo.InvariantCulture));
}

internal sealed class SelectionHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.ISelection, bridge, id)
{
    public override DBusValue? GetProperty(string name) => name == "NSelectedChildren" ? Int(Selected(Node).Count) : null;

    public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() =>
        new Dictionary<string, DBusValue> { ["NSelectedChildren"] = GetProperty("NSelectedChildren")! };

    private static List<AtspiNode> Selected(AtspiNode n) => AtspiSnapshot.SelectionItems(n).Where(i => AtspiSnapshot.IsSelected(n, i)).ToList();

    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        var items = AtspiSnapshot.SelectionItems(n);
        var selected = items.Where(i => AtspiSnapshot.IsSelected(n, i)).ToList();
        var multi = n.Has(Atspi.MultiSelectable);
        switch (m.Member)
        {
            case "GetSelectedChild":
                Expect(m, "i");
                var si = m.Body[0].GetInt32();
                if (si < 0 || si >= selected.Count)
                {
                    throw StructureErrors.BadIndex("selected child", si);
                }

                return [Bridge.Ref(selected[si])];
            case "IsChildSelected":
                Expect(m, "i");
                return [Bool(Item(items, m.Body[0].GetInt32()) is { } c && AtspiSnapshot.IsSelected(n, c))];
            case "SelectChild":
                Expect(m, "i");
                var pick = Item(items, m.Body[0].GetInt32());
                if (pick is null)
                {
                    return [Bool(false)];
                }

                // Selecting is what a person does to it: a click on a tab or option, or focus for a menu entry. A single-selection
                // container that already has it selected stays as it is.
                if (AtspiSnapshot.IsSelected(n, pick))
                {
                    return [Bool(true)];
                }

                return [Bool(n.AriaRole is "menu" or "menubar" ? Bridge.GrabFocus(pick) : Bridge.DoAction(pick))];
            case "DeselectChild":
                Expect(m, "i");
                return [Bool(multi && Item(items, m.Body[0].GetInt32()) is { } d && AtspiSnapshot.IsSelected(n, d) && Bridge.DoAction(d))];
            case "DeselectSelectedChild":
                Expect(m, "i");
                var sel = m.Body[0].GetInt32();
                return [Bool(multi && sel >= 0 && sel < selected.Count && Bridge.DoAction(selected[sel]))];
            case "SelectAll":
                var all = multi;
                foreach (var i in items.Where(i => all && !AtspiSnapshot.IsSelected(n, i)).ToList())
                {
                    all &= Bridge.DoAction(i);
                }

                return [Bool(all)];
            case "ClearSelection":
                var cleared = multi;
                foreach (var i in selected.Where(_ => cleared).ToList())
                {
                    cleared &= Bridge.DoAction(i);
                }

                return [Bool(cleared)];
            default:
                return null;
        }
    }

    private static AtspiNode? Item(List<AtspiNode> items, int i) => i >= 0 && i < items.Count ? items[i] : null;
}

internal sealed class TableHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.ITable, bridge, id)
{
    private static readonly string[] Names = ["NRows", "NColumns", "Caption", "Summary", "NSelectedRows", "NSelectedColumns"];

    public override DBusValue? GetProperty(string name)
    {
        var n = Node;
        var g = n.Grid;
        return name switch
        {
            "NRows" => Int(g?.Rows ?? 0),
            "NColumns" => Int(g?.Columns ?? 0),
            "Caption" => n.Caption is { } c ? Bridge.Ref(c) : AtspiBridge.NullRef,
            "Summary" => AtspiBridge.NullRef,
            "NSelectedRows" => Int(SelectedRows(n).Count),
            "NSelectedColumns" => Int(0),
            _ => null,
        };
    }

    public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() => Names.ToDictionary(k => k, k => GetProperty(k)!);

    private static List<int> SelectedRows(AtspiNode t)
    {
        var l = new List<int>();
        for (var r = 0; t.Grid is { } g && r < g.RowNodes.Count; r++)
        {
            if (g.RowNodes[r].Has(Atspi.Selected))
            {
                l.Add(r);
            }
        }

        return l;
    }

    private static AtspiNode CellAt(AtspiGrid g, int r, int c)
    {
        if (r < 0 || r >= g.Rows)
        {
            throw StructureErrors.BadIndex("row", r);
        }

        if (c < 0 || c >= g.Columns)
        {
            throw StructureErrors.BadIndex("column", c);
        }

        return g.Cells[r, c] ?? throw StructureErrors.BadIndex("cell at column", c);
    }

    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        var g = n.Grid ?? new AtspiGrid();
        switch (m.Member)
        {
            case "GetAccessibleAt":
                Expect(m, "ii");
                return [Bridge.Ref(CellAt(g, m.Body[0].GetInt32(), m.Body[1].GetInt32()))];
            case "GetIndexAt":
                Expect(m, "ii");
                _ = CellAt(g, m.Body[0].GetInt32(), m.Body[1].GetInt32());
                return [Int(checked(m.Body[0].GetInt32() * g.Columns + m.Body[1].GetInt32()))];
            case "GetRowAtIndex" or "GetColumnAtIndex":
                Expect(m, "i");
                var i = m.Body[0].GetInt32();
                if (g.Columns == 0 || i < 0 || i >= g.Rows * g.Columns)
                {
                    throw StructureErrors.BadIndex("cell", i);
                }

                return [Int(m.Member == "GetRowAtIndex" ? i / g.Columns : i % g.Columns)];
            case "GetRowColumnExtentsAtIndex":
                Expect(m, "i");
                var x = m.Body[0].GetInt32();
                if (g.Columns == 0 || x < 0 || x >= g.Rows * g.Columns)
                {
                    return [Bool(false), Int(0), Int(0), Int(0), Int(0), Bool(false)];
                }

                var cell = CellAt(g, x / g.Columns, x % g.Columns);
                return [Bool(true), Int(cell.Row), Int(cell.Column), Int(cell.RowSpan), Int(cell.ColumnSpan), Bool(g.RowNodes[cell.Row].Has(Atspi.Selected))];
            case "GetRowExtentAt":
                Expect(m, "ii");
                return [Int(CellAt(g, m.Body[0].GetInt32(), m.Body[1].GetInt32()).RowSpan)];
            case "GetColumnExtentAt":
                Expect(m, "ii");
                return [Int(CellAt(g, m.Body[0].GetInt32(), m.Body[1].GetInt32()).ColumnSpan)];
            case "GetRowHeader":
                Expect(m, "i");
                return [HeaderRef(g, m.Body[0].GetInt32(), true)];
            case "GetColumnHeader":
                Expect(m, "i");
                return [HeaderRef(g, m.Body[0].GetInt32(), false)];
            case "GetRowDescription":
                Expect(m, "i");
                return [Str(Header(g, m.Body[0].GetInt32(), true)?.Name ?? "")];
            case "GetColumnDescription":
                Expect(m, "i");
                return [Str(Header(g, m.Body[0].GetInt32(), false)?.Name ?? "")];
            case "GetSelectedRows":
                return [DBusValue.FromArray("i", SelectedRows(n).Select(Int))];
            case "GetSelectedColumns":
                return [DBusValue.FromArray("i", [])];
            case "IsRowSelected":
                Expect(m, "i");
                return [Bool(SelectedRows(n).Contains(m.Body[0].GetInt32()))];
            case "IsColumnSelected":
                Expect(m, "i");
                return [Bool(false)];
            case "IsSelected":
                Expect(m, "ii");
                return [Bool(SelectedRows(n).Contains(CellAt(g, m.Body[0].GetInt32(), m.Body[1].GetInt32()).Row))];
            case "AddRowSelection" or "RemoveRowSelection" or "AddColumnSelection" or "RemoveColumnSelection":
                // Which rows are selected is the page's: a person selects by clicking, and so does assistive technology, on the row itself.
                Expect(m, "i");
                return [Bool(false)];
            default:
                return null;
        }
    }

    internal static AtspiNode? Header(AtspiGrid g, int index, bool row)
    {
        if (index < 0 || index >= (row ? g.Rows : g.Columns))
        {
            throw StructureErrors.BadIndex(row ? "row" : "column", index);
        }

        for (var k = 0; k < (row ? g.Columns : g.Rows); k++)
        {
            if ((row ? g.Cells[index, k] : g.Cells[k, index]) is { } c && c.AriaRole == (row ? "rowheader" : "columnheader"))
            {
                return c;
            }
        }

        return null;
    }

    private DBusValue HeaderRef(AtspiGrid g, int index, bool row) => Header(g, index, row) is { } h ? Bridge.Ref(h) : AtspiBridge.NullRef;
}

internal sealed class TableCellHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.ITableCell, bridge, id)
{
    private static readonly string[] Names = ["ColumnSpan", "RowSpan", "Position", "Table", "ColumnHeaderCells", "RowHeaderCells"];

    public override DBusValue? GetProperty(string name)
    {
        var n = Node;
        return name switch
        {
            "ColumnSpan" => Int(n.ColumnSpan),
            "RowSpan" => Int(n.RowSpan),
            "Position" => DBusValue.FromStruct(Int(n.Row), Int(n.Column)),
            "Table" => n.TableNode is { } t ? Bridge.Ref(t) : AtspiBridge.NullRef,
            "ColumnHeaderCells" => Headers(n, false),
            "RowHeaderCells" => Headers(n, true),
            _ => null,
        };
    }

    public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() => Names.ToDictionary(k => k, k => GetProperty(k)!);

    // The header cells above (for columns) or beside (for rows) a cell, over all the columns or rows it spans.
    private DBusValue Headers(AtspiNode n, bool rows)
    {
        var found = new List<AtspiNode>();
        if (n.TableNode?.Grid is { } g)
        {
            var (from, count) = rows ? (n.Row, n.RowSpan) : (n.Column, n.ColumnSpan);
            for (var i = from; i < from + count; i++)
            {
                if (TableHandler.Header(g, i, rows) is { } h && h != n && !found.Contains(h))
                {
                    found.Add(h);
                }
            }
        }

        return DBusValue.FromArray("(so)", found.Select(Bridge.Ref));
    }

    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        return m.Member switch
        {
            "GetRowColumnSpan" => [Bool(true), Int(n.Row), Int(n.Column), Int(n.RowSpan), Int(n.ColumnSpan)],
            "GetColumnHeaderCells" => [Headers(n, false)],
            "GetRowHeaderCells" => [Headers(n, true)],
            _ => null,
        };
    }
}

internal sealed class HypertextHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.IHypertext, bridge, id)
{
    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        switch (m.Member)
        {
            case "GetNLinks":
                return [Int(n.Links.Count)];
            case "GetLink":
                Expect(m, "i");
                var i = m.Body[0].GetInt32();
                if (i < 0 || i >= n.Links.Count)
                {
                    throw StructureErrors.BadIndex("link", i);
                }

                return [Bridge.Ref(n.Links[i])];
            case "GetLinkIndex":
                Expect(m, "i");
                var offset = m.Body[0].GetInt32();
                return [Int(n.Links.FindIndex(l => l.LinkStart == offset))];
            default:
                return null;
        }
    }
}

internal sealed class HyperlinkHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.IHyperlink, bridge, id)
{
    private static readonly string[] Names = ["NAnchors", "StartIndex", "EndIndex"];

    // A link inside a container's text occupies one placeholder character of it; a link on its own has no place in a text.
    private static bool InText(AtspiNode n) => n.Parent is { } p && (p.Interfaces & AtspiInterfaces.Hypertext) != 0;

    public override DBusValue? GetProperty(string name)
    {
        var n = Node;
        return name switch
        {
            "NAnchors" => Int(1),
            "StartIndex" => Int(InText(n) ? n.LinkStart : 0),
            "EndIndex" => Int(InText(n) ? n.LinkStart + 1 : 0),
            _ => null,
        };
    }

    public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() => Names.ToDictionary(k => k, k => GetProperty(k)!);

    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        switch (m.Member)
        {
            case "GetObject":
                Expect(m, "i");
                return m.Body[0].GetInt32() == 0 ? [Bridge.Ref(n)] : throw StructureErrors.BadIndex("anchor", m.Body[0].GetInt32());
            case "GetURI":
                Expect(m, "i");
                return m.Body[0].GetInt32() == 0 ? [Str(n.Url ?? "")] : throw StructureErrors.BadIndex("anchor", m.Body[0].GetInt32());
            case "IsValid":
                return [Bool(true)];
            default:
                return null;
        }
    }
}

internal sealed class ImageHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.IImage, bridge, id)
{
    public override DBusValue? GetProperty(string name)
    {
        var n = Node;
        return name switch
        {
            "ImageDescription" => Str(n.Description.Length > 0 ? n.Description : n.Name),
            "ImageLocale" => Str(""),
            _ => null,
        };
    }

    public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() =>
        new Dictionary<string, DBusValue> { ["ImageDescription"] = GetProperty("ImageDescription")!, ["ImageLocale"] = GetProperty("ImageLocale")! };

    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        switch (m.Member)
        {
            case "GetImageExtents":
                Expect(m, "u");
                return [Rect(AtspiBridge.Extents(n, m.Body[0].GetUInt32()))];
            case "GetImagePosition":
                Expect(m, "u");
                var p = AtspiBridge.Extents(n, m.Body[0].GetUInt32());
                return [Int(p.X), Int(p.Y)];
            case "GetImageSize":
                var e = AtspiBridge.Extents(n, 0);
                return [Int(e.W), Int(e.H)];
            default:
                return null;
        }
    }
}
