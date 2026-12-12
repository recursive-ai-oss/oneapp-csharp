using System.Text;
using OneApp.Rendering;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Accessibility;
using RecursiveAI.OneHtml.Css;

namespace OneApp.Accessibility;

/// <summary>Which AT-SPI interfaces an object serves besides Accessible.</summary>
[Flags]
internal enum AtspiInterfaces : ushort
{
    None = 0,
    Component = 1,
    Action = 2,
    Text = 4,
    EditableText = 8,
    Value = 16,
    Selection = 32,
    Table = 64,
    TableCell = 128,
    Hypertext = 256,
    Hyperlink = 512,
    Image = 1024,
}

/// <summary>One stretch of a text with the same text attributes (AT-SPI names and values).</summary>
internal sealed record AtspiTextRun(int Start, int End, IReadOnlyDictionary<string, string> Attributes);

/// <summary>The cells of a table or grid placed on rows and columns, spans included.</summary>
internal sealed class AtspiGrid
{
    public int Rows;
    public int Columns;
    public AtspiNode?[,] Cells = new AtspiNode?[0, 0];
    public readonly List<AtspiNode> RowNodes = [];
}

/// <summary>One object of the accessibility bus: the application, a window, a page's document or an element or text of it.</summary>
internal sealed class AtspiNode
{
    public int Id;
    public string Key = "";
    public AtspiNode? Parent;
    public readonly List<AtspiNode> Children = [];
    public AppWindow? Window;
    public Node Dom;

    // The same element as an editable-document handle: a page node belongs to one snapshot and the page takes a new one with each edit, this stays valid.
    public MutableNode Source;
    public bool IsApplication;
    public bool IsFrame;
    public uint Role;
    public string RoleName = "";
    public string AriaRole = "";
    public string Name = "";
    public string Description = "";
    public ulong States;
    public AtspiInterfaces Interfaces;
    public string Text = "";
    public int Caret;
    public int SelectionStart;
    public int SelectionEnd;
    public (int X, int Y, int W, int H) Box;
    public double ValueNow;
    public double ValueMin;
    public double ValueMax;
    public string? ActionName;

    /// <summary>For a date, time or colour input, what it holds as the page shows it ("2026-03-14", "#336699"); empty for any other node.</summary>
    public string FieldValue = "";

    /// <summary>For the window's own controls that are not in the page (the find bar): what a request to press, focus or set the text of the object does.</summary>
    public Func<bool>? OnPress;
    public Func<bool>? OnFocus;
    public Func<string, bool>? OnSetText;
    public int Level;
    public bool IsTextControl;

    /// <summary>An element with <c>contenteditable</c>: its text and caret are the document's, not a form field's.</summary>
    public bool IsEditingHost;
    public int PosInSet;
    public int SetSize;

    /// <summary>Relations by AT-SPI relation type, to the objects they name.</summary>
    public readonly Dictionary<uint, List<AtspiNode>> Relations = [];

    /// <summary>For a table or grid: its cells on a grid. For a cell: its table's.</summary>
    public AtspiGrid? Grid;
    public AtspiNode? TableNode;
    public int Row;
    public int Column;
    public int RowSpan = 1;
    public int ColumnSpan = 1;
    public AtspiNode? Caption;

    /// <summary>For a container text with links: the links, in text order. For a link: where its placeholder sits in the container's text.</summary>
    public readonly List<AtspiNode> Links = [];
    public int LinkStart;
    public string? Url;

    /// <summary>0 not a live region, 1 polite, 2 assertive (WAI-ARIA <c>aria-live</c> and the roles that imply it).</summary>
    public int Live;
    public bool Atomic;
    public bool LiveBusy;
    public string Relevant = "additions text";

    /// <summary>What the object says when read as a whole (static text and the names of what has none), for announcing a live region's changes.</summary>
    public string Spoken = "";

    public IReadOnlyList<AtspiTextRun> Runs = [];
    public IReadOnlyDictionary<string, string> DefaultAttributes = new Dictionary<string, string>();

    public string Path => Id == 0 ? Atspi.RootPath : Atspi.PathPrefix + Id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public int IndexInParent => Parent?.Children.IndexOf(this) ?? -1;

    public bool Has(int state) => (States & Atspi.Bit(state)) != 0;
}

/// <summary>
/// The accessibility tree of every window of an app as AT-SPI objects, built from OneHtml's accessibility tree of each page. Each build is a fresh,
/// immutable picture; the bridge compares two of them to know what to announce. Objects keep their number across builds (the bridge hands out
/// the numbers by <see cref="AtspiNode.Key"/>), so a client's reference to a button stays good while the button exists.
/// </summary>
internal sealed partial class AtspiSnapshot
{
    private readonly Func<string, int> _idOf;
    private readonly AppHost _host;
    private readonly bool _anyWindowFocused;
    private readonly Dictionary<(AppWindow, int), AtspiNode> _byDom = [];
    private readonly List<(AtspiNode Node, AxNode Ax)> _related = [];
    private readonly List<AtspiNode> _order = [];

    private AtspiSnapshot(AppHost host, Func<string, int> idOf)
    {
        _host = host;
        _idOf = idOf;
        _anyWindowFocused = host.Windows.Any(w => !w.IsClosed && w.Window.IsFocused);
    }

    public AtspiNode Root { get; private set; } = null!;

    public Dictionary<int, AtspiNode> ById { get; } = [];

    /// <summary>The element that has keyboard focus in the focused window, or null.</summary>
    public AtspiNode? Focused { get; private set; }

    public static AtspiSnapshot Build(AppHost host, string appName, Func<string, int> idOf)
    {
        var s = new AtspiSnapshot(host, idOf);
        var root = s.Make("app", null);
        root.IsApplication = true;
        root.Role = Atspi.Application;
        root.RoleName = "application";
        root.Name = appName;
        s.Root = root;
        foreach (var w in host.Windows)
        {
            if (!w.IsClosed && w.Page is not null)
            {
                s.AddWindow(w, root);
            }
        }

        s.Finish();
        return s;
    }

    private AtspiNode Make(string key, AtspiNode? parent)
    {
        var n = new AtspiNode { Key = key, Id = _idOf(key), Parent = parent };
        parent?.Children.Add(n);
        ById[n.Id] = n;
        _order.Add(n);
        return n;
    }

    private void AddWindow(AppWindow w, AtspiNode root)
    {
        var page = w.Page!;
        var scale = w.Screen.Size.Scale;
        var key = "w" + w.Window.Id;
        var frame = Make(key, root);
        frame.Window = w;
        frame.IsFrame = true;
        frame.Role = w.IsPopup ? Atspi.PopupMenu : w.Parent is not null ? Atspi.Dialog : Atspi.Frame;
        frame.RoleName = w.IsPopup ? "popup menu" : w.Parent is not null ? "dialog" : "frame";
        frame.Name = w.Window.Title ?? "";
        frame.Interfaces = AtspiInterfaces.Component;
        frame.Box = (0, 0, w.Window.Width, w.Window.Height);
        frame.States = Atspi.Bit(Atspi.Enabled) | Atspi.Bit(Atspi.Sensitive) | Atspi.Bit(Atspi.Showing) | Atspi.Bit(Atspi.Visible);
        if (!w.IsPopup)
        {
            frame.States |= Atspi.Bit(Atspi.Resizable);
        }

        if (w.Window.IsFocused)
        {
            frame.States |= Atspi.Bit(Atspi.Active);
        }

        var doc = page.Page.Document;
        var styles = DocumentStyles.Create(doc, StyleContext.Default.WithMedia(page.StyleContext.Media)); // the window's own media features: a phone layout hides what a desktop one shows
        var tree = AccessibilityTree.Build(doc, styles);
        var d = Make(key + "/doc", frame);
        d.Window = w;
        d.Role = Atspi.DocumentWeb;
        d.RoleName = "document web";
        d.AriaRole = "document";
        d.Name = tree.Root.Name.Value;
        d.Interfaces = AtspiInterfaces.Component;
        d.Box = frame.Box;
        d.States = frame.States & ~(Atspi.Bit(Atspi.Active) | Atspi.Bit(Atspi.Resizable)) | Atspi.Bit(Atspi.Focusable);
        var ctx = new Context(w, page, scale, key, w.Window.IsFocused || !_anyWindowFocused, styles);
        // A modal dialog stays among the rest of the page and says it is modal (AT-SPI STATE_MODAL), as other toolkits do: taking the rest of the page
        // out of the tree destroyed the object a screen reader had focused, and it then said nothing of the dialog.
        foreach (var child in tree.Root.Children)
        {
            AddAx(child, d, default, ctx);
        }

        if (w.FindBarForAccessibility() is { } find)
        {
            AddFindBar(find, key, frame, ctx.FocusCounts);
        }
    }

    // The find bar is the window's own, drawn over the page and not part of its document, so its controls are objects of their own beside the document:
    // a search landmark holding the field, the count (a polite live region) and the three buttons.
    private void AddFindBar(FindBarAccess f, string key, AtspiNode frame, bool focusCounts)
    {
        const ulong basic = 0;
        var shown = Atspi.Bit(Atspi.Visible) | Atspi.Bit(Atspi.Showing) | Atspi.Bit(Atspi.Enabled) | Atspi.Bit(Atspi.Sensitive) | basic;
        AtspiNode Part(string name, AtspiNode parent, uint role, string roleName, string aria, string label, Box box, ulong states)
        {
            var n = Make(key + "/find" + name, parent);
            n.Window = frame.Window;
            n.Role = role;
            n.RoleName = roleName;
            n.AriaRole = aria;
            n.Name = label;
            n.Interfaces = AtspiInterfaces.Component;
            n.Box = (box.X, box.Y, box.W, box.H);
            n.States = shown | states;
            return n;
        }

        var bar = Part("", frame, Atspi.Landmark, "landmark", "search", "Find in page", f.Bar, 0);
        var field = Part("/query", bar, Atspi.Entry, "entry", "searchbox", "Find in page", f.Field, Atspi.Bit(Atspi.Focusable) | Atspi.Bit(Atspi.Editable) | Atspi.Bit(Atspi.SingleLine) | Atspi.Bit(Atspi.SelectableText));
        field.IsTextControl = true;
        field.Text = f.Query;
        field.Caret = f.Query.Length;
        field.SelectionStart = field.SelectionEnd = f.Query.Length;
        field.Interfaces |= AtspiInterfaces.Text | AtspiInterfaces.EditableText;
        field.OnFocus = () => f.FocusPart(0);
        field.OnSetText = text => f.SetQuery(text);

        // The count is drawn between the field and the buttons; its box is only that, so a hit on the field or a button finds that control.
        var countLeft = f.Field.X + f.Field.W;
        var count = new Box(countLeft, f.Bar.Y, Math.Max(0, f.Previous.X - countLeft), f.Bar.H);
        var status = Part("/count", bar, Atspi.StatusBar, "status bar", "status", "Matches", count, 0);
        status.Live = 1;
        status.Atomic = true;
        var said = Make(key + "/find/count/t0", status);
        said.Window = frame.Window;
        said.Role = Atspi.Static;
        said.RoleName = "static";
        said.AriaRole = "StaticText";
        said.Name = said.Text = f.Count;
        said.Interfaces = AtspiInterfaces.Component | AtspiInterfaces.Text;
        said.States = shown;
        said.Box = (count.X, count.Y, count.W, count.H);

        var buttons = new[] { (f.Previous, "prev", "Previous match", 1), (f.Next, "next", "Next match", 2), (f.Close, "close", "Close find bar", 3) };
        foreach (var (box, id, label, part) in buttons)
        {
            var b = Part("/" + id, bar, Atspi.PushButton, "push button", "button", label, box, Atspi.Bit(Atspi.Focusable));
            b.Interfaces |= AtspiInterfaces.Action;
            b.ActionName = "click";
            var p = part;
            b.OnPress = () => f.Press(p);
            b.OnFocus = () => f.FocusPart(p);
            if (f.FocusedPart == part && focusCounts)
            {
                b.States |= Atspi.Bit(Atspi.Focused);
                Focused = b;
            }
        }

        if (f.FocusedPart == 0 && focusCounts)
        {
            field.States |= Atspi.Bit(Atspi.Focused);
            Focused = field;
        }
    }

    private sealed record Context(AppWindow Window, InteractivePage Page, float Scale, string Key, bool FocusCounts, DocumentStyles Styles);

    private void AddAx(AxNode ax, AtspiNode parent, Node parentDom, Context c)
    {
        // A time, month, week or date-time field has the generic role in HTML-AAM, which the tree leaves out when it has no children to show. It is
        // still a control a person taps to choose a value, so it stays, named by its label.
        if ((ax.IsIgnored && !(ax.Kind == AxNodeKind.Element && IsPickerInput(ax.DomNode))) || ax.Kind == AxNodeKind.Generated)
        {
            foreach (var child in ax.Children)
            {
                AddAx(child, parent, parentDom, c);
            }

            return;
        }

        if (ax.Kind == AxNodeKind.Text)
        {
            AddText(ax, parent, parentDom, c);
            return;
        }

        var dom = ax.DomNode;
        var role = ax.Role;
        var textControl = dom.LocalName is "input" or "textarea" && role is "textbox" or "searchbox" or "combobox" or "spinbutton" or "textarea";
        var st = ax.States;
        var key = c.Key + "/" + (dom.Id.Length > 0 ? "#" + dom.Id : dom.LocalName + dom.Index);
        var n = Make(key, parent);
        n.Window = c.Window;
        n.Dom = dom;
        n.Source = dom.IsNull ? default : c.Page.MutableNodeOf(dom);
        n.AriaRole = role;
        n.IsTextControl = textControl;
        (n.Role, n.RoleName) = RoleOf(role, ax, dom);
        n.Name = LiveName(ax, parentDom, c.Page);
        if (!dom.IsNull && IsPickerInput(dom))
        {
            n.FieldValue = c.Page.GetValue(dom);
            if (n.Name.Length == 0)
            {
                n.Name = LabelOf(dom);
            }
        }

        n.Description = ax.Description.Value;
        n.Interfaces = AtspiInterfaces.Component;
        n.Level = st.Level ?? 0;
        n.PosInSet = st.PosInSet ?? 0;
        n.SetSize = st.SetSize ?? 0;
        n.Url = st.Url;
        if (!dom.IsNull)
        {
            _byDom[(c.Window, dom.Index)] = n;
        }

        if (ax.Relations.Count > 0 || ax.Name.RelatedElements.Count > 0 || ax.Description.RelatedElements.Count > 0)
        {
            _related.Add((n, ax));
        }

        SetLive(n, ax, c);

        // The tree is computed from the document the page was made with; attribute edits and form state live in the page. Where a state is
        // a plain attribute or form state, the page's current value replaces the tree's.
        var (disabled, chk, expanded, selected, pressed) = LiveStates(st, dom, c.Page);
        var states = Atspi.Bit(Atspi.Visible) | Atspi.Bit(Atspi.Showing);
        if (!disabled)
        {
            states |= Atspi.Bit(Atspi.Enabled) | Atspi.Bit(Atspi.Sensitive);
        }

        if (ax.Focus.IsFocusable)
        {
            states |= Atspi.Bit(Atspi.Focusable);
        }

        if (!dom.IsNull && dom == c.Page.FocusedElement && c.FocusCounts)
        {
            states |= Atspi.Bit(Atspi.Focused);
            Focused = n;
        }

        if (chk is { } cv)
        {
            states |= Atspi.Bit(Atspi.Checkable);
            states |= cv == AxTristate.True ? Atspi.Bit(Atspi.Checked) : cv == AxTristate.Mixed ? Atspi.Bit(Atspi.Indeterminate) : 0;
        }

        if (pressed == AxTristate.True)
        {
            states |= Atspi.Bit(Atspi.Pressed);
        }

        if (expanded is { } ex)
        {
            states |= Atspi.Bit(Atspi.Expandable) | Atspi.Bit(ex ? Atspi.Expanded : Atspi.Collapsed);
        }

        if (selected is { } sel)
        {
            states |= Atspi.Bit(Atspi.Selectable) | (sel ? Atspi.Bit(Atspi.Selected) : 0);
        }

        if (st.Required)
        {
            states |= Atspi.Bit(Atspi.Required);
        }

        if (st.Invalid is { } inv && inv != "false")
        {
            states |= Atspi.Bit(Atspi.InvalidEntry);
        }

        if (st.ReadOnly)
        {
            states |= Atspi.Bit(Atspi.ReadOnly);
        }

        if (st.Modal || c.Window.Screen.Components?.IsModalDialog(dom) == true)
        {
            states |= Atspi.Bit(Atspi.Modal);
        }

        if (st.Busy)
        {
            states |= Atspi.Bit(Atspi.Busy);
        }

        if (st.HasPopup is { } hp && hp != "false")
        {
            states |= Atspi.Bit(Atspi.HasPopup);
        }

        if (st.MultiSelectable)
        {
            states |= Atspi.Bit(Atspi.MultiSelectable);
        }

        states |= st.Orientation == "vertical" ? Atspi.Bit(Atspi.Vertical) : st.Orientation == "horizontal" ? Atspi.Bit(Atspi.Horizontal) : 0;
        n.States = states;

        if (!dom.IsNull)
        {
            var r = c.Page.Layout.GetBoundingClientRect(dom);
            // The page sits inside the safe area on a phone, so its boxes are shifted by the page's origin to be in the window's pixels, which is
            // where a client's tap or a screen reader's focus ring lands.
            var (ox, oy) = (c.Window.Screen.OriginX, c.Window.Screen.OriginY);
            n.Box = ((int)Math.Round(r.X * c.Scale) + ox, (int)Math.Round(r.Y * c.Scale) + oy, (int)Math.Round(r.Width * c.Scale), (int)Math.Round(r.Height * c.Scale));

            // The options of a select that is not open have no box of their own (the list only lays out while it shows). A phone's accessibility
            // service wants somewhere to put a tap or a focus ring, so an option takes the box of what holds it, ending at the select.
            if (n.Box.W == 0 && n.Box.H == 0 && dom.LocalName is "option" or "optgroup" && parent.Box.W > 0)
            {
                n.Box = parent.Box;
            }

            // An element in a canvas's fallback content has no box of its own: its bounds are the ring the canvas drew for it.
            if (c.Window.Screen.Components?.TryFocusRingBox(dom, out var ring) == true)
            {
                n.Box = ((int)Math.Round(ring.X * c.Scale) + ox, (int)Math.Round(ring.Y * c.Scale) + oy, (int)Math.Round(ring.Width * c.Scale), (int)Math.Round(ring.Height * c.Scale));
            }
        }

        if (textControl)
        {
            // A password field's text never leaves the page: the picture holds one bullet for each character, so no reader of it (the AT-SPI
            // handlers, the platform bridges, an action that copies text) can come to the secret. Offsets and lengths are the same either way.
            n.Text = n.Role == Atspi.PasswordText ? new string('\u2022', c.Page.GetValue(dom).Length) : c.Page.GetValue(dom);
            n.Interfaces |= AtspiInterfaces.Text;
            n.States |= Atspi.Bit(Atspi.SelectableText) | Atspi.Bit(dom.LocalName == "textarea" || st.Multiline ? Atspi.MultiLine : Atspi.SingleLine);
            if (!st.ReadOnly && !disabled)
            {
                n.Interfaces |= AtspiInterfaces.EditableText;
                n.States |= Atspi.Bit(Atspi.Editable);
            }

            if (c.Page.GetSelection(dom, out var start, out var end))
            {
                n.SelectionStart = Math.Min(start, end);
                n.SelectionEnd = Math.Max(start, end);
                n.Caret = end;
            }
            else
            {
                n.Caret = n.Text.Length;
                n.SelectionStart = n.SelectionEnd = n.Caret;
            }
        }
        else if (!dom.IsNull && !disabled && IsHost(c.Page, n, dom))
        {
            AddEditingHost(n, dom, st, c);
        }

        if (st.ValueNow is { } now && role is "slider" or "spinbutton" or "progressbar" or "meter" or "scrollbar")
        {
            n.Interfaces |= AtspiInterfaces.Value;
            n.ValueNow = now;
            n.ValueMin = st.ValueMin ?? 0;
            n.ValueMax = st.ValueMax ?? 100;
        }

        if (n.Role == Atspi.Image)
        {
            n.Interfaces |= AtspiInterfaces.Image;
        }

        if (n.Role == Atspi.Link)
        {
            n.Interfaces |= AtspiInterfaces.Hyperlink;
        }

        if (role is "cell" or "gridcell" or "columnheader" or "rowheader")
        {
            n.ColumnSpan = Span(c.Page, dom, "colspan", "aria-colspan");
            n.RowSpan = Span(c.Page, dom, "rowspan", "aria-rowspan");
        }

        if (!dom.IsNull && (textControl || ax.Kind == AxNodeKind.Element))
        {
            var a = Attributes(c, dom);
            n.DefaultAttributes = a;
            if (textControl)
            {
                n.Runs = [new AtspiTextRun(0, n.Text.Length, a)];
            }
        }

        if (!disabled && (ActionOf(role, dom) ?? (!dom.IsNull && IsPickerInput(dom) ? "click" : null)) is { } action)
        {
            n.Interfaces |= AtspiInterfaces.Action;
            n.ActionName = action;
        }

        foreach (var child in ax.Children)
        {
            AddAx(child, n, dom, c);
        }
    }

    // The inputs a person fills in by choosing from a picker: dates and times, and colours.
    private static bool IsPickerInput(Node dom) =>
        dom.LocalName == "input" && dom.GetAttribute("type")?.Trim().ToLowerInvariant() is "date" or "time" or "datetime-local" or "month" or "week" or "color";

    // The text of the label a field has: aria-label, a label that names it with for, or a label around it (HTML 4.10.4).
    private static string LabelOf(Node input)
    {
        if (input.GetAttribute("aria-label") is { Length: > 0 } aria)
        {
            return Collapse(aria);
        }

        var id = input.Id;
        if (id.Length > 0)
        {
            for (var root = input; !root.IsNull; root = root.Parent)
            {
                if (root.Parent.IsNull)
                {
                    foreach (var label in root.GetElementsByTagName("label"))
                    {
                        if (label.GetAttribute("for") == id)
                        {
                            return Collapse(label.TextContent ?? string.Empty);
                        }
                    }
                }
            }
        }

        for (var up = input.Parent; !up.IsNull; up = up.Parent)
        {
            if (up.IsElement && up.LocalName == "label")
            {
                return Collapse(up.TextContent ?? string.Empty);
            }
        }

        return string.Empty;
    }

    private static (bool Disabled, AxTristate? Checked, bool? Expanded, bool? Selected, AxTristate? Pressed) LiveStates(AxStates st, Node dom, InteractivePage page)
    {
        var disabled = st.Disabled;
        if (dom.LocalName is "button" or "input" or "select" or "textarea" or "fieldset" or "optgroup" or "option")
        {
            disabled = page.GetAttribute(dom, "disabled") is not null;
        }

        if (page.GetAttribute(dom, "aria-disabled") is { } ad)
        {
            disabled = ad == "true";
        }

        var chk = st.Checked;
        if (dom.LocalName == "input" && dom.GetAttribute("type") is "checkbox" or "radio" && chk != AxTristate.Mixed)
        {
            chk = page.IsChecked(dom) ? AxTristate.True : AxTristate.False;
        }
        else if (page.GetAttribute(dom, "aria-checked") is { } ac)
        {
            chk = ac == "true" ? AxTristate.True : ac == "mixed" ? AxTristate.Mixed : AxTristate.False;
        }

        var expanded = page.GetAttribute(dom, "aria-expanded") is { } ae ? ae == "true" : PopoverInvokers.ShowingTarget(page, dom) ?? st.Expanded;
        var selected = page.GetAttribute(dom, "aria-selected") is { } asel ? asel == "true" : st.Selected;
        var pressed = page.GetAttribute(dom, "aria-pressed") is { } ap ? (ap == "true" ? AxTristate.True : ap == "mixed" ? AxTristate.Mixed : AxTristate.False) : st.Pressed;
        return (disabled, chk, expanded, selected, pressed);
    }

    private void AddText(AxNode ax, AtspiNode parent, Node parentDom, Context c)
    {
        // Where the parent already carries this text as its name (a button's label), a second object would make a reader say it twice.
        if (ax.Parent is { Kind: AxNodeKind.Element } p && p.Name.Source == AxTextSource.Contents && !p.IsIgnored)
        {
            return;
        }

        var text = LiveName(ax, parentDom, c.Page);
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var index = parent.Children.Count;
        var n = Make(parent.Key + "/t" + index, parent);
        n.Window = c.Window;
        n.Role = Atspi.Static;
        n.RoleName = "static";
        n.AriaRole = "StaticText";
        n.Name = text;
        n.Text = text;
        n.Interfaces = AtspiInterfaces.Component | AtspiInterfaces.Text;
        n.States = Atspi.Bit(Atspi.Visible) | Atspi.Bit(Atspi.Showing) | Atspi.Bit(Atspi.Enabled) | Atspi.Bit(Atspi.Sensitive) | Atspi.Bit(Atspi.MultiLine);
        n.Box = parent.Box;
        if (!parentDom.IsNull)
        {
            n.DefaultAttributes = Attributes(c, parentDom);
            n.Runs = [new AtspiTextRun(0, text.Length, n.DefaultAttributes)];
        }
    }

    // The page keeps the text a listener set beside its document, so a tree built from the document has the text the page was made with.
    // Where an element holds exactly one text node, the text now replaces it (and a name taken from that text).
    private static string LiveName(AxNode node, Node parentDom, InteractivePage page)
    {
        var name = node.Name.Value;
        var el = node.Kind == AxNodeKind.Text ? parentDom : node.DomNode;
        if (el.IsNull || el.LocalName is "input" or "textarea" || el.FirstChild.IsNull || !el.FirstChild.NextSibling.IsNull)
        {
            return name;
        }

        var stale = Collapse(el.TextContent ?? string.Empty);
        var live = Collapse(page.GetTextContent(el));
        // An element whose role takes no name from its content (a plain block of text) has an empty name and keeps it; its text is its child.
        return stale != live && (node.Kind == AxNodeKind.Text || name.Length > 0 && name == stale) ? live : name;
    }

    internal static string Collapse(string s)
    {
        var sb = new StringBuilder(s.Length);
        var space = false;
        foreach (var ch in s)
        {
            if (char.IsWhiteSpace(ch))
            {
                space = sb.Length > 0;
            }
            else
            {
                if (space)
                {
                    sb.Append(' ');
                    space = false;
                }

                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    // What a click does for this role, named the way a person would say it. Null for roles a reader does not press.
    private static string? ActionOf(string role, Node dom) => role switch
    {
        "button" or "checkbox" or "radio" or "switch" or "tab" or "menuitem" or "menuitemcheckbox" or "menuitemradio" or "option" or "treeitem" or "combobox" => "click",
        "link" => "jump",
        _ => dom.LocalName is "summary" ? "click" : null,
    };

    // WAI-ARIA roles to AT-SPI roles, following the Core-AAM mapping tables; the second value is the AT-SPI role name.
    private static (uint Role, string Name) RoleOf(string role, AxNode ax, Node dom)
    {
        switch (role)
        {
            case "button": return ax.States.Pressed is not null ? (Atspi.ToggleButton, "toggle button") : (Atspi.PushButton, "push button");
            case "link": return (Atspi.Link, "link");
            case "heading": return (Atspi.Heading, "heading");
            case "textbox" or "searchbox":
                return dom.LocalName == "input" && string.Equals(dom.GetAttribute("type")?.Trim(), "password", StringComparison.OrdinalIgnoreCase) ? (Atspi.PasswordText, "password text") : (Atspi.Entry, "entry");
            case "checkbox": return (Atspi.CheckBox, "check box");
            case "radio": return (Atspi.RadioButton, "radio button");
            case "switch": return (Atspi.ToggleButton, "toggle button");
            case "combobox": return (Atspi.ComboBox, "combo box");
            case "listbox": return (Atspi.ListBox, "list box");
            case "list": return (Atspi.List, "list");
            case "listitem" or "option": return (Atspi.ListItem, "list item");
            case "img" or "image" or "graphics-symbol": return (Atspi.Image, "image");
            case "paragraph": return (Atspi.Paragraph, "paragraph");
            case "main" or "banner" or "navigation" or "complementary" or "contentinfo" or "region" or "search":
                return (Atspi.Landmark, "landmark");
            case "form": return (Atspi.Form, "form");
            case "article": return (Atspi.Article, "article");
            case "separator": return (Atspi.Separator, "separator");
            case "slider": return (Atspi.Slider, "slider");
            case "spinbutton": return (Atspi.SpinButton, "spin button");
            case "progressbar": return (Atspi.ProgressBar, "progress bar");
            case "meter": return (Atspi.LevelBar, "level bar");
            case "tab": return (Atspi.PageTab, "page tab");
            case "tablist": return (Atspi.PageTabList, "page tab list");
            case "tabpanel": return (Atspi.Panel, "panel");
            case "table" or "grid" or "treegrid": return (Atspi.Table, "table");
            case "row": return (Atspi.TableRow, "table row");
            case "cell" or "gridcell": return (Atspi.TableCell, "table cell");
            case "columnheader": return (Atspi.ColumnHeader, "column header");
            case "rowheader": return (Atspi.RowHeader, "row header");
            case "menu": return (Atspi.Menu, "menu");
            case "menubar": return (Atspi.MenuBar, "menu bar");
            case "menuitem": return (Atspi.MenuItem, "menu item");
            case "menuitemcheckbox": return (Atspi.CheckMenuItem, "check menu item");
            case "menuitemradio": return (Atspi.RadioMenuItem, "radio menu item");
            case "toolbar": return (Atspi.ToolBar, "tool bar");
            case "tooltip": return (Atspi.ToolTip, "tool tip");
            case "tree": return (Atspi.Tree, "tree");
            case "treeitem": return (Atspi.TreeItem, "tree item");
            case "dialog" or "alertdialog": return (role == "dialog" ? Atspi.Dialog : Atspi.Alert, role == "dialog" ? "dialog" : "alert");
            case "alert": return (Atspi.Notification, "notification");
            case "status": return (Atspi.StatusBar, "status bar");
            case "log": return (Atspi.Log, "log");
            case "timer": return (Atspi.Timer, "timer");
            case "marquee": return (Atspi.Marquee, "marquee");
            // Core-AAM 1.2 maps group and radiogroup to ROLE_PANEL; a figure has no closer role than the grouping.
            case "group" or "radiogroup": return (Atspi.Panel, "panel");
            case "figure": return (Atspi.Grouping, "grouping");
            case "scrollbar": return (Atspi.ScrollBar, "scroll bar");
            case "blockquote": return (Atspi.BlockQuote, "block quote");
            case "caption" or "figcaption": return (Atspi.Caption, "caption");
            case "term": return (Atspi.DescriptionTerm, "description term");
            case "definition": return (Atspi.DescriptionValue, "description value");
            case "mark": return (Atspi.Mark, "mark");
            case "LabelText": return (Atspi.Label, "label");
            case "StaticText": return (Atspi.Static, "static");
            case "generic" or "none" or "presentation" or "": return (Atspi.Section, "section");
            default: return (Atspi.Section, "section");
        }
    }
}
