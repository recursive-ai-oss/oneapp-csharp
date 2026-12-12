using OnePlatform.DBus;

namespace OneApp.Accessibility;

// The AT-SPI2 object interfaces of one object, answering calls from assistive technology. Each handler looks its object up by number at the
// moment of the call, so a call that arrives after the object is gone gets an UnknownObject error instead of stale data. Handlers run on the
// UI thread (the connection's dispatcher is the host's Post), which is also the thread the snapshot is built on.

internal abstract class AtspiHandler : DBusInterfaceHandler
{
    protected AtspiHandler(string iface, AtspiBridge bridge, int id)
        : base(iface)
    {
        Bridge = bridge;
        Id = id;
    }

    protected AtspiBridge Bridge { get; }

    protected int Id { get; }

    protected AtspiNode Node => Bridge.Resolve(Id);

    protected static readonly DBusValue[] None = [];

    // Calls are checked against the signature the interface definition gives, so a client that sends something else gets InvalidArgs.
    protected static void Expect(DBusMessage m, string signature)
    {
        var sig = string.Concat(m.Body.Select(b => b.Signature));
        if (sig != signature)
        {
            throw new DBusErrorException("org.freedesktop.DBus.Error.InvalidArgs", "Expected arguments (" + signature + ") but got (" + sig + ").");
        }
    }

    protected static DBusValue Bool(bool v) => DBusValue.FromBoolean(v);

    protected static DBusValue Str(string v) => DBusValue.FromString(v);

    protected static DBusValue Int(int v) => DBusValue.FromInt32(v);

    protected static DBusValue Rect((int X, int Y, int W, int H) r) =>
        DBusValue.FromStruct(Int(r.X), Int(r.Y), Int(r.W), Int(r.H));
}

internal sealed class AccessibleHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.IAccessible, bridge, id)
{
    public override DBusValue? GetProperty(string name)
    {
        var n = Node;
        return name switch
        {
            "Name" => Str(n.Name),
            "Description" => Str(n.Description),
            "Parent" => Bridge.ParentRef(n),
            "ChildCount" => Int(n.Children.Count),
            "Locale" => Str(""),
            "AccessibleId" => Str(""),
            _ => null,
        };
    }

    public override IReadOnlyDictionary<string, DBusValue> GetAllProperties()
    {
        var d = new Dictionary<string, DBusValue>();
        foreach (var name in new[] { "Name", "Description", "Parent", "ChildCount", "Locale", "AccessibleId" })
        {
            d[name] = GetProperty(name)!;
        }

        return d;
    }

    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        switch (m.Member)
        {
            case "GetChildAtIndex":
                Expect(m, "i");
                var i = m.Body[0].GetInt32();
                if (i < 0 || i >= n.Children.Count)
                {
                    throw new DBusErrorException("org.freedesktop.DBus.Error.InvalidArgs", "No child " + i);
                }

                return [Bridge.Ref(n.Children[i])];
            case "GetChildren":
                return [DBusValue.FromArray("(so)", n.Children.Select(Bridge.Ref))];
            case "GetIndexInParent":
                return [Int(n.IndexInParent)];
            case "GetRelationSet":
                return [DBusValue.FromArray("(ua(so))", n.Relations.OrderBy(r => r.Key).Select(r =>
                    DBusValue.FromStruct(DBusValue.FromUInt32(r.Key), DBusValue.FromArray("(so)", r.Value.Select(Bridge.Ref)))))];
            case "GetRole":
                return [DBusValue.FromUInt32(n.Role)];
            case "GetRoleName" or "GetLocalizedRoleName":
                return [Str(n.RoleName)];
            case "GetState":
                return [DBusValue.FromArray("u", [DBusValue.FromUInt32((uint)n.States), DBusValue.FromUInt32((uint)(n.States >> 32))])];
            case "GetAttributes":
                return [Attributes(n)];
            case "GetApplication":
                return [Bridge.Ref(Bridge.Snapshot.Root)];
            case "GetInterfaces":
                return [DBusValue.FromStrings(Interfaces(n))];
            default:
                return null;
        }
    }

    internal static IEnumerable<string> Interfaces(AtspiNode n)
    {
        yield return Atspi.IAccessible;
        if (n.IsApplication)
        {
            yield return Atspi.IApplication;
        }

        if ((n.Interfaces & AtspiInterfaces.Component) != 0)
        {
            yield return Atspi.IComponent;
        }

        if ((n.Interfaces & AtspiInterfaces.Action) != 0)
        {
            yield return Atspi.IAction;
        }

        if ((n.Interfaces & AtspiInterfaces.Text) != 0)
        {
            yield return Atspi.IText;
        }

        if ((n.Interfaces & AtspiInterfaces.EditableText) != 0)
        {
            yield return Atspi.IEditableText;
        }

        if ((n.Interfaces & AtspiInterfaces.Value) != 0)
        {
            yield return Atspi.IValue;
        }

        foreach (var (flag, name) in StructureInterfaces)
        {
            if ((n.Interfaces & flag) != 0)
            {
                yield return name;
            }
        }
    }

    private static readonly (AtspiInterfaces Flag, string Name)[] StructureInterfaces =
    [
        (AtspiInterfaces.Selection, Atspi.ISelection), (AtspiInterfaces.Table, Atspi.ITable), (AtspiInterfaces.TableCell, Atspi.ITableCell),
        (AtspiInterfaces.Hypertext, Atspi.IHypertext), (AtspiInterfaces.Hyperlink, Atspi.IHyperlink), (AtspiInterfaces.Image, Atspi.IImage),
    ];

    private static DBusValue Attributes(AtspiNode n)
    {
        var a = new List<KeyValuePair<DBusValue, DBusValue>>();
        void Add(string k, string v) => a.Add(new(DBusValue.FromString(k), DBusValue.FromString(v)));
        if (n.IsApplication)
        {
            Add("toolkit", "OneApp");
        }
        else
        {
            if (n.AriaRole.Length > 0)
            {
                Add("xml-roles", n.AriaRole);
            }

            if (!n.Dom.IsNull)
            {
                Add("tag", n.Dom.LocalName);
                if (n.Dom.Id.Length > 0)
                {
                    Add("id", n.Dom.Id);
                }
            }

            // Core-AAM: a text field's hint is the object attribute placeholder-text.
            if (n.Placeholder.Length > 0)
            {
                Add("placeholder-text", n.Placeholder);
            }

            if (n.Level > 0)
            {
                Add("level", n.Level.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            if (n.PosInSet > 0)
            {
                Add("posinset", n.PosInSet.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            if (n.SetSize > 0)
            {
                Add("setsize", n.SetSize.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            // Core-AAM: a live region says so itself, and everything inside it says which region it is in.
            if (n.Live > 0)
            {
                Add("live", n.Live == 2 ? "assertive" : "polite");
                Add("atomic", n.Atomic ? "true" : "false");
                Add("relevant", n.Relevant);
            }

            for (var r = n; r is not null; r = r.Parent)
            {
                if (r.Live > 0)
                {
                    Add("container-live", r.Live == 2 ? "assertive" : "polite");
                    Add("container-atomic", r.Atomic ? "true" : "false");
                    Add("container-relevant", r.Relevant);
                    if (r.LiveBusy)
                    {
                        Add("container-busy", "true");
                    }

                    break;
                }
            }
        }

        return DBusValue.FromDictionary("s", "s", a);
    }
}

// The registry-side cache: one call hands a client every object of the app, so it does not ask object by object.
internal sealed class CacheHandler(AtspiBridge bridge) : AtspiHandler(Atspi.ICache, bridge, 0)
{
    public override DBusValue[]? HandleMethodCall(DBusMessage m) =>
        m.Member == "GetItems" ? [DBusValue.FromArray("((so)(so)(so)iiassusau)", Bridge.Snapshot.ById.Values.OrderBy(n => n.Id).Select(Bridge.CacheItem))] : null;
}

internal sealed class ApplicationHandler(AtspiBridge bridge) : AtspiHandler(Atspi.IApplication, bridge, 0)
{
    public override DBusValue? GetProperty(string name) => name switch
    {
        "ToolkitName" => Str("OneApp"),
        "Version" => Str(typeof(ApplicationHandler).Assembly.GetName().Version?.ToString(3) ?? "0"),
        "AtspiVersion" => Str("2.1"),
        "Id" => Int(Bridge.ApplicationId),
        _ => null,
    };

    public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() =>
        new Dictionary<string, DBusValue> { ["ToolkitName"] = GetProperty("ToolkitName")!, ["Version"] = GetProperty("Version")!, ["AtspiVersion"] = GetProperty("AtspiVersion")!, ["Id"] = GetProperty("Id")! };

    public override bool SetProperty(string name, DBusValue value)
    {
        if (name != "Id" || value.Signature != "i")
        {
            return false;
        }

        Bridge.ApplicationId = value.GetInt32();
        return true;
    }

    public override DBusValue[]? HandleMethodCall(DBusMessage m) => m.Member switch
    {
        "GetLocale" => [Str("")],
        "GetApplicationBusAddress" => [Str("")],
        _ => null,
    };
}

internal sealed class ComponentHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.IComponent, bridge, id)
{
    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        switch (m.Member)
        {
            case "Contains":
                Expect(m, "iiu");
                return [Bool(AtspiBridge.Contains(n, m.Body[0].GetInt32(), m.Body[1].GetInt32(), m.Body[2].GetUInt32()))];
            case "GetAccessibleAtPoint":
                Expect(m, "iiu");
                var hit = AtspiBridge.At(n, m.Body[0].GetInt32(), m.Body[1].GetInt32(), m.Body[2].GetUInt32());
                return [hit is null ? AtspiBridge.NullRef : Bridge.Ref(hit)];
            case "GetExtents":
                Expect(m, "u");
                return [Rect(AtspiBridge.Extents(n, m.Body[0].GetUInt32()))];
            case "GetPosition":
                Expect(m, "u");
                var p = AtspiBridge.Extents(n, m.Body[0].GetUInt32());
                return [Int(p.X), Int(p.Y)];
            case "GetSize":
                var e = AtspiBridge.Extents(n, 0);
                return [Int(e.W), Int(e.H)];
            case "GetLayer":
                return [DBusValue.FromUInt32(n.IsFrame ? 7u : 3u)];
            case "GetMDIZOrder":
                return [DBusValue.FromInt16(0)];
            case "GrabFocus":
                return [Bool(Bridge.GrabFocus(n))];
            case "GetAlpha":
                return [DBusValue.FromDouble(1.0)];
            case "SetExtents":
            case "SetPosition":
            case "SetSize":
            case "ScrollTo":
            case "ScrollToPoint":
                // A page's layout belongs to the page: assistive technology cannot move or resize an element.
                return [Bool(false)];
            default:
                return null;
        }
    }
}

internal sealed class ActionHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.IAction, bridge, id)
{
    public override DBusValue? GetProperty(string name) => name == "NActions" ? Int(Node.ActionName is null ? 0 : 1) : null;

    public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() => new Dictionary<string, DBusValue> { ["NActions"] = GetProperty("NActions")! };

    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        var name = n.ActionName ?? "";
        switch (m.Member)
        {
            case "GetName" or "GetLocalizedName" or "GetDescription":
                Expect(m, "i");
                return [Str(m.Body[0].GetInt32() == 0 ? name : "")];
            case "GetKeyBinding":
                Expect(m, "i");
                return [Str("")];
            case "GetActions":
                return [DBusValue.FromArray("(sss)", n.ActionName is null ? [] : [DBusValue.FromStruct(Str(name), Str(""), Str(""))])];
            case "DoAction":
                Expect(m, "i");
                return [Bool(m.Body[0].GetInt32() == 0 && n.ActionName is not null && Bridge.DoAction(n))];
            default:
                return null;
        }
    }
}

internal sealed class TextHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.IText, bridge, id)
{
    public override DBusValue? GetProperty(string name)
    {
        var n = Node;
        return name switch
        {
            "CharacterCount" => Int(AtspiBridge.TextOf(n).Length),
            "CaretOffset" => Int(n.Caret),
            _ => null,
        };
    }

    public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() =>
        new Dictionary<string, DBusValue> { ["CharacterCount"] = GetProperty("CharacterCount")!, ["CaretOffset"] = GetProperty("CaretOffset")! };

    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        var t = AtspiBridge.TextOf(n);
        switch (m.Member)
        {
            case "GetText":
                Expect(m, "ii");
                var (s, e) = (m.Body[0].GetInt32(), m.Body[1].GetInt32());
                if (e < 0 || e > t.Length)
                {
                    e = t.Length;
                }

                return [Str(s < 0 || s > e ? "" : t[s..e])];
            case "SetCaretOffset":
                Expect(m, "i");
                return [Bool(Bridge.SetSelection(n, m.Body[0].GetInt32(), m.Body[0].GetInt32()))];
            case "GetCharacterAtOffset":
                Expect(m, "i");
                var o = m.Body[0].GetInt32();
                return [Int(o >= 0 && o < t.Length ? char.ConvertToUtf32(t, o) : 0)];
            case "GetStringAtOffset":
                Expect(m, "iu");
                return Piece(TextRanges.At(t, m.Body[0].GetInt32(), m.Body[1].GetUInt32()));
            case "GetTextAtOffset":
                Expect(m, "iu");
                return Piece(TextRanges.At(t, m.Body[0].GetInt32(), TextRanges.FromBoundary(m.Body[1].GetUInt32())));
            case "GetTextBeforeOffset":
                Expect(m, "iu");
                var at = TextRanges.At(t, m.Body[0].GetInt32(), TextRanges.FromBoundary(m.Body[1].GetUInt32()));
                return Piece(TextRanges.At(t, at.Start - 1, TextRanges.FromBoundary(m.Body[1].GetUInt32())), at.Start <= 0);
            case "GetTextAfterOffset":
                Expect(m, "iu");
                var cur = TextRanges.At(t, m.Body[0].GetInt32(), TextRanges.FromBoundary(m.Body[1].GetUInt32()));
                return Piece(TextRanges.At(t, cur.End, TextRanges.FromBoundary(m.Body[1].GetUInt32())), cur.End >= t.Length);
            case "GetNSelections":
                return [Int(n.SelectionEnd > n.SelectionStart ? 1 : 0)];
            case "GetSelection":
                Expect(m, "i");
                if (m.Body[0].GetInt32() != 0 || n.SelectionEnd <= n.SelectionStart)
                {
                    throw new DBusErrorException("org.freedesktop.DBus.Error.InvalidArgs", "No such selection");
                }

                return [DBusValue.FromStruct(Int(n.SelectionStart), Int(n.SelectionEnd))];
            case "AddSelection":
                Expect(m, "ii");
                return [Bool(Bridge.SetSelection(n, m.Body[0].GetInt32(), m.Body[1].GetInt32()))];
            case "SetSelection":
                Expect(m, "iii");
                return [Bool(m.Body[0].GetInt32() == 0 && Bridge.SetSelection(n, m.Body[1].GetInt32(), m.Body[2].GetInt32()))];
            case "RemoveSelection":
                Expect(m, "i");
                return [Bool(m.Body[0].GetInt32() == 0 && Bridge.SetSelection(n, n.Caret, n.Caret))];
            case "GetCharacterExtents":
                Expect(m, "iu");
                return Four(AtspiBridge.Extents(n, m.Body[1].GetUInt32()));
            case "GetRangeExtents":
                Expect(m, "iiu");
                return Four(AtspiBridge.Extents(n, m.Body[2].GetUInt32()));
            case "GetOffsetAtPoint":
                Expect(m, "iiu");
                return [Int(-1)];
            case "GetBoundedRanges":
                return [DBusValue.FromArray("(iisv)", [])];
            case "GetAttributes":
                Expect(m, "i");
                return Run(n, m.Body[0].GetInt32(), t.Length);
            case "GetAttributeRun":
                // Every run carries its complete set of attributes, so the defaults add nothing to it.
                Expect(m, "ib");
                return Run(n, m.Body[0].GetInt32(), t.Length);
            case "GetDefaultAttributes" or "GetDefaultAttributeSet":
                return [Dict(n.DefaultAttributes)];
            case "GetAttributeValue":
                Expect(m, "is");
                _ = Run(n, m.Body[0].GetInt32(), t.Length);
                return [Str(RunAt(n, m.Body[0].GetInt32())?.Attributes.GetValueOrDefault(m.Body[1].GetString()) ?? "")];
            case "ScrollSubstringTo" or "ScrollSubstringToPoint":
                return [Bool(false)];
            default:
                return null;
        }
    }

    // The text interface answers extents as four separate results (x, y, width, height), unlike the component's one rectangle.
    private static DBusValue[] Four((int X, int Y, int W, int H) r) => [Int(r.X), Int(r.Y), Int(r.W), Int(r.H)];

    private static AtspiTextRun? RunAt(AtspiNode n, int offset) => n.Runs.FirstOrDefault(r => offset >= r.Start && offset < r.End);

    private static DBusValue Dict(IReadOnlyDictionary<string, string> a) =>
        DBusValue.FromDictionary("s", "s", a.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => new KeyValuePair<DBusValue, DBusValue>(Str(e.Key), Str(e.Value))));

    private static DBusValue[] Run(AtspiNode n, int offset, int length)
    {
        if (offset < 0 || offset > length)
        {
            throw StructureErrors.BadIndex("offset", offset);
        }

        return RunAt(n, offset) is { } r ? [Dict(r.Attributes), Int(r.Start), Int(r.End)] : [Dict(new Dictionary<string, string>()), Int(offset), Int(offset)];
    }

    private static DBusValue[] Piece((string Text, int Start, int End) r, bool empty = false) =>
        empty ? [Str(""), Int(0), Int(0)] : [Str(r.Text), Int(r.Start), Int(r.End)];
}

internal sealed class EditableTextHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.IEditableText, bridge, id)
{
    public override DBusValue[]? HandleMethodCall(DBusMessage m)
    {
        var n = Node;
        var t = n.Text;
        switch (m.Member)
        {
            case "SetTextContents":
                Expect(m, "s");
                return [Bool(n.IsEditingHost ? Bridge.Edit(n, 0, t.Length, m.Body[0].GetString(), m.Body[0].GetString().Length) : Bridge.ReplaceText(n, m.Body[0].GetString(), -1))];
            case "InsertText":
                Expect(m, "isi");
                var pos = m.Body[0].GetInt32();
                var text = m.Body[1].GetString();
                var len = m.Body[2].GetInt32();
                if (pos < 0 || pos > t.Length || len < 0)
                {
                    return [Bool(false)];
                }

                if (len < text.Length)
                {
                    text = text[..len];
                }

                return [Bool(Bridge.Edit(n, pos, pos, text, pos + text.Length))];
            case "DeleteText":
                Expect(m, "ii");
                var (s, e) = (m.Body[0].GetInt32(), m.Body[1].GetInt32());
                if (s < 0 || e < s || e > t.Length)
                {
                    return [Bool(false)];
                }

                return [Bool(Bridge.Edit(n, s, e, "", s))];
            case "CopyText" or "CutText":
                Expect(m, "ii");
                return [Bool(Bridge.Clipboard(n, m.Member, m.Body[0].GetInt32(), m.Body[1].GetInt32(), 0))];
            case "PasteText":
                Expect(m, "i");
                return [Bool(m.Body[0].GetInt32() >= 0 && m.Body[0].GetInt32() <= t.Length && Bridge.Clipboard(n, m.Member, 0, 0, m.Body[0].GetInt32()))];
            default:
                return null;
        }
    }
}

internal sealed class ValueHandler(AtspiBridge bridge, int id) : AtspiHandler(Atspi.IValue, bridge, id)
{
    public override DBusValue? GetProperty(string name)
    {
        var n = Node;
        return name switch
        {
            "MinimumValue" => DBusValue.FromDouble(n.ValueMin),
            "MaximumValue" => DBusValue.FromDouble(n.ValueMax),
            "MinimumIncrement" => DBusValue.FromDouble(0),
            "CurrentValue" => DBusValue.FromDouble(n.ValueNow),
            "Text" => Str(""),
            _ => null,
        };
    }

    public override IReadOnlyDictionary<string, DBusValue> GetAllProperties()
    {
        var d = new Dictionary<string, DBusValue>();
        foreach (var name in new[] { "MinimumValue", "MaximumValue", "MinimumIncrement", "CurrentValue", "Text" })
        {
            d[name] = GetProperty(name)!;
        }

        return d;
    }

    // The value is the page's: a slider moves by keys and pointer like any other. Assistive technology reads it.
    public override DBusValue[]? HandleMethodCall(DBusMessage m) => null;
}

/// <summary>Pieces of a text by AT-SPI's granularities.</summary>
internal static class TextRanges
{
    // Granularities: 0 character, 1 word, 2 sentence, 3 line, 4 paragraph.
    public static uint FromBoundary(uint boundary) => boundary switch
    {
        0 => 0,
        1 or 2 => 1,
        3 or 4 => 2,
        _ => 3,
    };

    public static (string Text, int Start, int End) At(string t, int offset, uint granularity)
    {
        if (offset < 0 || offset > t.Length)
        {
            return ("", 0, 0);
        }

        int start, end;
        switch (granularity)
        {
            case 0:
                start = offset;
                end = Math.Min(t.Length, offset + 1);
                break;
            case 1:
                var space = offset >= t.Length || char.IsWhiteSpace(t[offset]);
                start = offset;
                while (start > 0 && char.IsWhiteSpace(t[start - 1]) == space)
                {
                    start--;
                }

                end = offset;
                while (end < t.Length && !char.IsWhiteSpace(t[end]))
                {
                    end++;
                }

                while (end < t.Length && char.IsWhiteSpace(t[end]) && t[end] != '\n')
                {
                    end++;
                }

                break;
            default:
                // Sentences and paragraphs are taken as lines: a text field's text has no finer structure to offer.
                start = offset > 0 ? t.LastIndexOf('\n', Math.Min(offset, t.Length) - 1) + 1 : 0;
                var nl = offset < t.Length ? t.IndexOf('\n', offset) : -1;
                end = nl < 0 ? t.Length : nl + 1;
                break;
        }

        return (t[start..end], start, end);
    }
}
