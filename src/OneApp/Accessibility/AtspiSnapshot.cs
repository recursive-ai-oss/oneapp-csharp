using System.Globalization;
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
internal class AtspiGrid
{
    public int Rows;
    public int Columns;
    public AtspiNode?[,] Cells = new AtspiNode?[0, 0];
    public readonly List<AtspiNode> RowNodes = [];

    /// <summary>How many rows the table has now.</summary>
    public virtual int RowCount => Rows;

    /// <summary>How many columns the table has now.</summary>
    public virtual int ColumnCount => Columns;

    /// <summary>How many rows from the top a column's header is looked for in.</summary>
    public virtual int HeaderRows => int.MaxValue;

    /// <summary>The rows that are selected (<c>aria-selected</c>), as row indexes.</summary>
    public virtual IEnumerable<int> SelectedRows()
    {
        for (var r = 0; r < RowNodes.Count; r++)
        {
            if (RowNodes[r].Has(Atspi.Selected))
            {
                yield return r;
            }
        }
    }

    /// <summary>Whether the row at an index is selected.</summary>
    public virtual bool IsRowSelected(int row) => RowAt(row)?.Has(Atspi.Selected) == true;

    /// <summary>The row object at a row index, or null where there is none.</summary>
    public virtual AtspiNode? RowAt(int row) => (uint)row < (uint)RowNodes.Count ? RowNodes[row] : null;

    /// <summary>The cell that covers a place, or null where none does. Both indexes are in range.</summary>
    public virtual AtspiNode? CellAt(int row, int column) => Cells[row, column];
}

/// <summary>
/// The grid of a table whose rows are not all made: rows and cells are found from what the page's accessibility tree says of each one's place, as they
/// are asked for, so nothing is worked out over the rows until a client reads one.
/// </summary>
internal sealed class AtspiLazyGrid(AtspiNode table) : AtspiGrid
{
    // How far above a row a cell that spans rows is looked for.
    private const int SpanLookBack = 16;

    public override int RowCount => table.TreeRowCount;

    public override int ColumnCount => table.TreeColumnCount;

    public override int HeaderRows => SpanLookBack;

    /// <summary>Of the rows a client has been given only: finding every selected row would make every row.</summary>
    public override IEnumerable<int> SelectedRows() => table.MadeRows().Where(r => r.Has(Atspi.Selected)).Select(r => r.TreeRowIndex - 1).Where(i => i >= 0).Order();

    /// <summary>The row objects are the children of the table, or of the row groups under it, that have the role of a row; each is found by the row index the page gives it.</summary>
    public override AtspiNode? RowAt(int row) => row < 0 ? null : Search(table, row, 0);

    private static AtspiNode? Search(AtspiNode from, int row, int depth)
    {
        // Very many children are probed whether or not they are all made (a client may have asked for them all), so a row costs a few looks, not a pass over the list.
        if (from.Lazy is not null || from.ChildCount > 64)
        {
            return Probe(from, row);
        }

        for (var i = 0; i < from.ChildCount; i++)
        {
            if (from.ChildAt(i) is not { } c)
            {
                continue;
            }

            if (c.AriaRole == "row")
            {
                if (c.TreeRowIndex - 1 == row)
                {
                    return c;
                }
            }
            else if (depth < 6 && c.Role != Atspi.Static && c.Role != Atspi.Table && !AtspiSnapshot.IsCellNode(c) && Search(c, row, depth + 1) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // In a holder of very many children the row is at about its own number: the guess is moved by how far off the row found is, and when that does not settle
    // (rows and other things mixed) the children, which come in the page's order, are halved on their row index.
    private static AtspiNode? Probe(AtspiNode holder, int row)
    {
        var n = holder.ChildCount;
        var guess = Math.Min(row, n - 1);
        for (var step = 0; step < 6 && guess >= 0 && guess < n; step++)
        {
            if (holder.ChildAt(guess) is not { } c)
            {
                return null;
            }

            if (c.AriaRole != "row")
            {
                // A row group among them (a table head) holds rows of its own.
                if (c.Lazy is null && Search(c, row, 1) is { } inside)
                {
                    return inside;
                }

                guess++;
                continue;
            }

            var delta = c.TreeRowIndex - 1 - row;
            if (delta == 0)
            {
                return c;
            }

            guess -= delta;
        }

        int lo = 0, hi = n - 1;
        while (lo <= hi)
        {
            var mid = lo + (hi - lo) / 2;
            var at = mid;
            while (at <= hi && holder.ChildAt(at) is { } x && x.AriaRole != "row")
            {
                at++;
            }

            if (at > hi || holder.ChildAt(at) is not { } r)
            {
                hi = mid - 1;
                continue;
            }

            var index = r.TreeRowIndex - 1;
            if (index == row)
            {
                return r;
            }

            if (index < row)
            {
                lo = at + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return null;
    }

    public override AtspiNode? CellAt(int row, int column)
    {
        for (var up = 0; up <= SpanLookBack && up <= row; up++)
        {
            if (RowAt(row - up) is not { } r)
            {
                continue;
            }

            for (var i = 0; i < r.ChildCount; i++)
            {
                if (r.ChildAt(i) is { } c && AtspiSnapshot.IsCellNode(c) && c.Column <= column && column < c.Column + c.ColumnSpan && up < Math.Max(1, c.RowSpan))
                {
                    return c;
                }
            }
        }

        return null;
    }
}

/// <summary>One object of the accessibility bus: the application, a window, a page's document or an element or text of it.</summary>
internal sealed class AtspiNode
{
    public int Id;
    public string Key = "";
    public AtspiNode? Parent;
    private List<AtspiNode> _children = [];

    /// <summary>Where the children are not made yet, in a picture made for a platform's accessibility service: they are made as they are asked for (<see cref="ChildAt"/>), or all together when the list itself is read.</summary>
    internal AtspiSnapshot.LazyChildren? Lazy;

    /// <summary>For an object that stands in the children of a lazy holder: its place among them.</summary>
    internal int LazyIndex = -1;

    /// <summary>Counts the changes of a lazy holder's list of children, which cannot be compared id by id without making them all.</summary>
    internal int ChildrenVersion;

    /// <summary>For the copy kept before a lazy holder changed: it was lazy, so its list of children was not copied, and <see cref="ChildrenVersion"/> says which list it had.</summary>
    internal bool FrozenLazy;

    /// <summary>For that copy: the elements the holder's children stood for, and the children that were made, which are the ones a client can have seen.</summary>
    internal MutableNode[]? FrozenSources;
    internal List<AtspiNode>? FrozenMade;

    /// <summary>The children, in order. Reading it makes the children of a lazy holder, all of them; <see cref="ChildCount"/> and <see cref="ChildAt"/> do not.</summary>
    public List<AtspiNode> Children
    {
        get
        {
            if (Lazy is { } l)
            {
                l.MakeAll(this);
            }

            return _children;
        }

        set
        {
            Lazy = null;
            _children = value;
        }
    }

    /// <summary>How many children the object has, without making them.</summary>
    public int ChildCount => Lazy?.Count ?? _children.Count;

    /// <summary>The child at a position, making just that one when the holder is lazy; null past the end.</summary>
    public AtspiNode? ChildAt(int index) => Lazy is { } l ? l.At(this, index) : (uint)index < (uint)_children.Count ? _children[index] : null;

    // Children of an object with very many are mostly laid out one after another, so the one at a point is found by halving the list on their
    // tops, which makes only the few it looks at. When that finds none (the children overlap or are not in order) the caller looks at all of them.
    internal IEnumerable<AtspiNode> MadeRows()
    {
        var found = new List<AtspiNode>();
        CollectMadeRows(this, found, 0);
        return found;
    }

    private static void CollectMadeRows(AtspiNode from, List<AtspiNode> rows, int depth)
    {
        foreach (var c in from.Lazy is { } lazy ? lazy.Made() : from._children)
        {
            if (c.AriaRole == "row")
            {
                rows.Add(c);
            }
            else if (depth < 6 && c.Role != Atspi.Table && c.Role != Atspi.Static && !AtspiSnapshot.IsCellNode(c))
            {
                CollectMadeRows(c, rows, depth + 1);
            }
        }
    }

    internal AtspiNode? ChildAtPoint(float x, float y)
    {
        int lo = 0, hi = ChildCount - 1, at = -1;
        while (lo <= hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (ChildAt(mid) is not { } m)
            {
                return null;
            }

            if (m.Box.Y <= y)
            {
                at = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        for (var i = at; i >= 0 && i > at - 3; i--)
        {
            if (ChildAt(i) is { } c && x >= c.Box.X && y >= c.Box.Y && x < c.Box.X + c.Box.W && y < c.Box.Y + c.Box.H)
            {
                return c;
            }
        }

        return null;
    }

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

    /// <summary>For a text field: the hint it shows while empty (<c>placeholder</c>, else <c>aria-placeholder</c>); empty for none.</summary>
    public string Placeholder = "";
    public ulong States;
    public AtspiInterfaces Interfaces;
    public string Text = "";
    public int Caret;
    public int SelectionStart;
    public int SelectionEnd;
    private (int X, int Y, int W, int H) _box;

    /// <summary>Where the page's layout puts the object now, in the window's pixels. Asked of the page each time, so a scroll or a relayout that touches no object of the picture is still seen.</summary>
    public Func<(int X, int Y, int W, int H)>? BoxSource;

    public (int X, int Y, int W, int H) Box
    {
        get => BoxSource is null ? _box : BoxSource();
        set
        {
            _box = value;
            BoxSource = null;
        }
    }

    /// <summary>True for an object whose text, value or state can change without the document changing (form state, selection, popovers): a look at what changed visits these.</summary>
    public bool Volatile;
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

    // Where an object stands among its set (position and size) and what a table says of its rows and columns change when a sibling comes or goes,
    // and the page's accessibility tree does not report that as a change of the sibling. They are read from the page's tree as it is when asked
    // (the way Box is), never kept: PositionSource is null for an object built without a page element and for a copy kept to compare with.
    private AxStates? _positions;

    /// <summary>Asks the page's tree for the positions of the element the object was made from, now.</summary>
    public Func<AxStates?>? PositionSource;

    internal AxStates? Positions => PositionSource?.Invoke() ?? _positions;

    /// <summary>The object's position in its set, from 1, or 0 where the page says nothing.</summary>
    public int PosInSet => Positions?.PosInSet ?? 0;

    /// <summary>The size of the object's set, or 0 where the page says nothing.</summary>
    public int SetSize => Positions?.SetSize ?? 0;

    /// <summary>Relations by AT-SPI relation type, to the objects they name.</summary>
    public Dictionary<uint, List<AtspiNode>> Relations = [];

    /// <summary>The elements (by their handle in the page) this object's relations name, resolved or not, so a target that appears later is found.</summary>
    public List<ulong>? RelationTargetKeys;

    /// <summary>For a table or grid: its cells on a grid. For a cell: its table's.</summary>
    public AtspiGrid? Grid;
    public AtspiNode? TableNode;
    private int _row;
    private int _column;

    /// <summary>For a cell of a table whose rows are made as they are asked for: its place is the page's, read when asked, not kept.</summary>
    internal bool LivePlace;

    /// <summary>The cell's row in its table, from 0.</summary>
    public int Row
    {
        get => LivePlace ? Math.Max(0, TreeRowIndex - 1) : _row;
        set => _row = value;
    }

    /// <summary>The cell's column in its table, from 0.</summary>
    public int Column
    {
        get => LivePlace ? Math.Max(0, TreeColumnIndex - 1) : _column;
        set => _column = value;
    }

    /// <summary>What the page's accessibility tree says of a table's place, from 1, or 0 where it says nothing: a table's row and column counts, a row's position and a cell's row and column.</summary>
    public int TreeRowCount => Math.Max(0, Positions?.RowCount ?? 0);
    public int TreeColumnCount => Math.Max(0, Positions?.ColCount ?? 0);
    public int TreeRowIndex => Math.Max(0, Positions?.RowIndex ?? 0);
    public int TreeColumnIndex => Math.Max(0, Positions?.ColIndex ?? 0);
    public int RowSpan = 1;
    public int ColumnSpan = 1;

    /// <summary>The spans as the markup gives them; <see cref="RowSpan"/> is that cut to the rows the table has.</summary>
    public int RawRowSpan = 1;

    /// <summary>The cell says <c>rowspan="0"</c> (or <c>aria-rowspan="0"</c>): it covers the rest of its row group. <see cref="RawRowSpan"/> stays 1, the AT-SPI grid cuts spans itself.</summary>
    public bool RowSpanToEnd;
    public int RawColumnSpan = 1;
    public AtspiNode? Caption;

    /// <summary>For a container text with links: the links, in text order. For a link: where its placeholder sits in the container's text.</summary>
    public List<AtspiNode> Links = [];
    public int LinkStart;
    public string? Url;

    /// <summary>0 not a live region, 1 polite, 2 assertive (WAI-ARIA <c>aria-live</c> and the roles that imply it).</summary>
    public int Live;
    public bool Atomic;
    public bool LiveBusy;
    public string Relevant = "additions text";

    /// <summary>What the object says when read as a whole (static text and the names of what has none), for announcing a live region's changes. Worked out when asked.</summary>
    public string Spoken => FrozenSpoken ?? AtspiSnapshot.SpokenOf(this);

    /// <summary>For the copy of a live region kept before it changed: what it said then.</summary>
    public string? FrozenSpoken;

    /// <summary>For the copy of a selection container kept before it changed: the objects it had selected then.</summary>
    public string? FrozenSelection;

    /// <summary>A copy of the object as it is now, with its own list of children, for comparing with it after it changes. The objects around it are not copied.</summary>
    public AtspiNode Freeze()
    {
        var c = (AtspiNode)MemberwiseClone();
        if (Lazy is not null)
        {
            // Making a big holder's children to keep a copy of the list would cost what the lazy list saves; its version stands for the list.
            c.FrozenSources = Lazy.Sources;
            c.FrozenMade = Lazy.Made().ToList();
            c.Lazy = null;
            c._children = [];
            c.FrozenLazy = true;
        }
        else
        {
            c.Children = [.. _children];
        }

        c.LazyIndex = -1;
        if (Links.Count > 0)
        {
            c.Links = [.. Links];
        }

        if (Relations.Count > 0)
        {
            c.Relations = Relations.ToDictionary(r => r.Key, r => new List<AtspiNode>(r.Value));
        }

        c.FrozenSpoken = Live > 0 ? AtspiSnapshot.SpokenOf(this) : null;
        c.FrozenSelection = (Interfaces & AtspiInterfaces.Selection) != 0 ? AtspiSnapshot.SelectedIds(this) : null;
        c._box = Box;
        c.BoxSource = null;
        c._positions = Positions;
        c.PositionSource = null;
        return c;
    }

    /// <summary>Puts back what building the object from the page sets, so it can be built again in place; what ties it to other objects (parent, children, relations, tables, links) stays.</summary>
    public void ResetBuilt()
    {
        Dom = default;
        Source = default;
        IsTextControl = false;
        IsEditingHost = false;
        Role = 0;
        RoleName = "";
        AriaRole = "";
        Name = "";
        Description = "";
        Placeholder = "";
        States = 0;
        Interfaces = AtspiInterfaces.None;
        Text = "";
        Caret = 0;
        SelectionStart = 0;
        SelectionEnd = 0;
        _box = default;
        BoxSource = null;
        ValueNow = 0;
        ValueMin = 0;
        ValueMax = 0;
        ActionName = null;
        FieldValue = "";
        Level = 0;
        _positions = null;
        PositionSource = null;
        RowSpan = 1;
        ColumnSpan = 1;
        RawRowSpan = 1;
        RowSpanToEnd = false;
        RawColumnSpan = 1;
        Url = null;
        Live = 0;
        Atomic = false;
        LiveBusy = false;
        Relevant = "additions text";
        Runs = [];
        DefaultAttributes = new Dictionary<string, string>();
        Volatile = false;
    }

    public IReadOnlyList<AtspiTextRun> Runs = [];
    public IReadOnlyDictionary<string, string> DefaultAttributes = new Dictionary<string, string>();

    public string Path => Id == 0 ? Atspi.RootPath : Atspi.PathPrefix + Id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public int IndexInParent => Parent is null ? -1 : Parent.Lazy is not null && LazyIndex >= 0 ? LazyIndex : Parent.Children.IndexOf(this);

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
    private bool _anyWindowFocused;
    private readonly Dictionary<(AppWindow, ulong), AtspiNode> _byDom = [];
    private readonly List<(AtspiNode Node, AxNode Ax)> _related = [];
    private readonly List<AtspiNode> _order = [];
    private readonly HashSet<AtspiNode> _volatile = [];

    // The objects that name each element, by the element's handle in its window's page.
    private readonly Dictionary<(AppWindow, ulong), HashSet<AtspiNode>> _relationTargets = [];

    /// <summary>While a picture is being patched, what changed in it is noted here.</summary>
    internal AtspiChangeLog? Log;

    private AtspiSnapshot(AppHost host, Func<string, int> idOf, bool lazy, int lazyMinimum, bool atspi)
    {
        _host = host;
        _idOf = idOf;
        _lazy = lazy;
        _atspi = atspi;
        _lazyMinimum = lazyMinimum;
        _anyWindowFocused = host.Windows.Any(w => !w.IsClosed && w.Window.IsFocused);
    }

    /// <summary>What a window's part of the picture was made from, kept so that a later look can bring it up to date instead of building it again.</summary>
    internal sealed class WindowState
    {
        public required AppWindow Window;
        public required Context Context;
        public required AccessibilityTree Tree;
        public required AtspiNode Frame;
        public required AtspiNode Document;

        /// <summary>The working-document snapshot the tree was built over; null when the page's document is not one (every change builds again).</summary>
        public RecursiveAI.OneHtml.Mutation.WorkingSnapshot? Snapshot;

        /// <summary>Whether the window's find bar was part of the picture.</summary>
        public bool HasFindBar;
    }

    internal readonly Dictionary<AppWindow, WindowState> Windows = [];

    /// <summary>How many objects were built or built again from the page while making this picture and patching it since.</summary>
    public int ObjectsBuilt { get; internal set; }

    public AtspiNode Root { get; private set; } = null!;

    public Dictionary<int, AtspiNode> ById { get; } = [];

    /// <summary>The element that has keyboard focus in the focused window, or null.</summary>
    public AtspiNode? Focused { get; internal set; }

    /// <summary>Builds the picture of every window.</summary>
    /// <param name="host">The app.</param>
    /// <param name="appName">The application object's name.</param>
    /// <param name="idOf">The number of the object with a key.</param>
    /// <param name="lazy">
    /// Make the picture for a platform's accessibility service, which asks about one object at a time: the children of an object with very many are made as
    /// they are asked for, and what only the AT-SPI bridge reads (table grids, selection, text with links, relations) is not worked out.
    /// What a client reads from any object is what a whole build gives.
    /// </param>
    /// <param name="lazyMinimum">With <paramref name="lazy"/>: how many children make an object's children lazy.</param>
    /// <param name="atspi">
    /// With <paramref name="lazy"/>: the picture serves the AT-SPI bridge, so what only it reads (relations, table grids, selection, text with links) is worked out
    /// for each object as it is made, and a table whose rows are not all made gets a grid that finds rows and cells as they are asked for.
    /// </param>
    public static AtspiSnapshot Build(AppHost host, string appName, Func<string, int> idOf, bool lazy = false, int lazyMinimum = DefaultLazyMinimum, bool atspi = false)
    {
        var s = new AtspiSnapshot(host, idOf, lazy, lazyMinimum, atspi);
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
        s.EnsureFocusMade();
        return s;
    }

    private AtspiNode Make(string key, AtspiNode? parent)
    {
        var n = new AtspiNode { Key = key, Id = _idOf(key), Parent = parent };
        parent?.Children.Add(n);
        ById[n.Id] = n;
        if (!_patching)
        {
            _order.Add(n);
        }
        else
        {
            _patchAdded.Add(n);
        }

        Log?.NoteAdded(n);
        return n;
    }

    // An element the picture shows no object for, its children standing in its parent's list.
    private static bool PassesThrough(AxNode ax) => ax.IsIgnored || ax.Kind == AxNodeKind.Generated;

    // ---- Children made as they are asked for ----

    /// <summary>Holders with at least this many children (looking through the elements the picture leaves out) make them as they are asked for.</summary>
    internal const int DefaultLazyMinimum = 256;

    private readonly bool _lazy;
    private readonly bool _atspi;

    // Whether what only the AT-SPI bridge reads is worked out over the picture (a lazy picture for a platform's service leaves it).
    private bool Extras => !_lazy || _atspi;
    private readonly int _lazyMinimum;
    private int _lazyHolders;

    /// <summary>Whether some object has children that are not made yet.</summary>
    internal bool HasLazy => _lazyHolders > 0;

    /// <summary>The children an object with very many has, not made until they are asked for: where they come from and which are made.</summary>
    internal sealed class LazyChildren(AtspiSnapshot snapshot, AppWindow window, MutableNode[] sources, AtspiNode?[]? made = null)
    {
        private readonly AtspiNode?[] _made = made ?? new AtspiNode?[sources.Length];
        private Dictionary<ulong, int>? _index;

        public AppWindow Window => window;

        public int Count => sources.Length;

        public MutableNode SourceAt(int index) => sources[index];

        public MutableNode[] Sources => sources;

        /// <summary>The place of the child made from the element with this handle, or -1.</summary>
        public int IndexOf(ulong key)
        {
            if (_index is null)
            {
                _index = new Dictionary<ulong, int>(sources.Length);
                for (var i = 0; i < sources.Length; i++)
                {
                    _index.TryAdd(sources[i].Key, i);
                }
            }

            return _index.GetValueOrDefault(key, -1);
        }

        /// <summary>The children made so far.</summary>
        public IEnumerable<AtspiNode> Made() => _made.OfType<AtspiNode>();

        public AtspiNode? At(AtspiNode holder, int index) =>
            (uint)index >= (uint)_made.Length ? null : _made[index] ??= snapshot.MakeLazyChild(holder, this, index);

        /// <summary>Makes every child and turns the holder into one with a plain list.</summary>
        public void MakeAll(AtspiNode holder)
        {
            var list = new List<AtspiNode>(_made.Length);
            for (var i = 0; i < _made.Length; i++)
            {
                if (At(holder, i) is { } n)
                {
                    list.Add(n);
                }
            }

            snapshot._lazyHolders--;
            holder.Children = list;
        }
    }

    // Whether a node of the accessibility tree has at least <paramref name="need"/> children the picture would show under it.
    private static bool ExposesAtLeast(AxNode e, ref int need)
    {
        foreach (var child in e.Children)
        {
            if (PassesThrough(child))
            {
                if (ExposesAtLeast(child, ref need))
                {
                    return true;
                }
            }
            else if (--need <= 0)
            {
                return true;
            }
        }

        return false;
    }

    // Gives a new object with very many children a lazy list of them, when they are all elements the picture can find again by their handle
    // (a child that is text the picture shows, or a scroll part, is made with the rest). Returns false when the children are to be made now.
    private bool TryLazyChildren(AxNode e, AtspiNode holder, Node holderDom, Context c)
    {
        var need = _lazyMinimum;
        if (!_lazy || _patching || !ExposesAtLeast(e, ref need))
        {
            return false;
        }

        var exposed = new List<(AxNode? Ax, ScrollPart? Part)>();
        ExposeIn(e, c, exposed);
        var sources = new List<MutableNode>(exposed.Count);
        foreach (var (ax, part) in exposed)
        {
            if (part is not null || ax is null)
            {
                return false;
            }

            if (ax.Kind == AxNodeKind.Text)
            {
                if (TextWanted(ax, holderDom, c) is not null)
                {
                    return false;
                }

                continue;
            }

            var source = SourceOf(c.Window, ax.DomNode);
            if (source.IsNull)
            {
                return false;
            }

            sources.Add(source);
        }

        holder.Lazy = new LazyChildren(this, c.Window, [.. sources]);
        _lazyHolders++;
        return true;
    }

    // Makes the object for one child of a lazy holder from the page as it is now, children of its own included. Making it is no change of the
    // picture: nothing is noted for a client, and it is made as a build makes it, not as a patch does.
    private AtspiNode? MakeLazyChild(AtspiNode holder, LazyChildren lazy, int index)
    {
        if (!Windows.TryGetValue(lazy.Window, out var ws) || lazy.Window.Page is not { } page)
        {
            return null;
        }

        // The element as the tree was built over it: after a failed patch the page has gone on, and the picture is still of the version it showed.
        var source = lazy.SourceAt(index);
        Node dom;
        AxNode? ax;
        try
        {
            dom = ws.Snapshot is { } at && at.Contains(source) ? at.ToNode(source) : page.NodeOf(source);
            ax = dom.IsNull ? null : ws.Tree.Find(dom);
        }
        catch (ArgumentException)
        {
            return null;
        }

        if (ax is null)
        {
            return null;
        }

        var (patching, log) = (_patching, Log);
        _patching = false;
        Log = null;
        try
        {
            var c = ws.Context;
            var n = new AtspiNode { Key = ElementKey(ax, c), Parent = holder, LazyIndex = index };
            n.Id = _idOf(n.Key);
            ById[n.Id] = n;
            Fill(ax, n, holder, holder.Dom, c);
            if (!TryLazyChildren(ax, n, ax.DomNode, c))
            {
                AddChildren(ax, n, ax.DomNode, c);
            }

            if (_atspi)
            {
                DeriveSubtree(n);
            }

            return n;
        }
        finally
        {
            (_patching, Log) = (patching, log);
        }
    }

    /// <summary>Makes every object of the picture, so it can be read or compared as a whole.</summary>
    internal void MakeAllObjects()
    {
        if (_lazyHolders == 0)
        {
            return;
        }

        var stack = new Stack<AtspiNode>();
        stack.Push(Root);
        while (stack.Count > 0)
        {
            foreach (var child in stack.Pop().Children)
            {
                stack.Push(child);
            }
        }
    }

    /// <summary>Makes the objects that stand for an element and the ones around it, down from the document, so the picture has the object a client asks about by what the page knows (its focus, a point).</summary>
    internal void MakeFor(AppWindow w, Node dom)
    {
        if (_lazyHolders == 0 || dom.IsNull || !Windows.TryGetValue(w, out var ws))
        {
            return;
        }

        var chain = new List<Node>();
        for (var a = dom; !a.IsNull; a = a.Parent)
        {
            chain.Add(a);
        }

        var holder = ws.Document;
        for (var k = chain.Count - 1; k >= 0; k--)
        {
            var key = SourceKey(w, chain[k]);
            if (_byDom.TryGetValue((w, key), out var made))
            {
                holder = made;
            }
            else if (holder.Lazy is { } lazy && lazy.IndexOf(key) is var i and >= 0)
            {
                if (lazy.At(holder, i) is not { } child)
                {
                    return;
                }

                holder = child;
            }
        }
    }

    // Where a screen reader is: the focused element, or the descendant it names as current (WAI-ARIA, aria-activedescendant) while that one is
    // on screen. A combobox keeps the keys in its field and moves only this.
    internal static Node FocusTarget(InteractivePage page)
    {
        var focused = page.FocusedElement;
        if (!focused.IsNull && page.GetAttribute(focused, "aria-activedescendant") is { Length: > 0 } id)
        {
            var named = page.Page.Document.GetElementById(id);
            if (!named.IsNull && page.Layout.GetBoundingClientRect(named) is { Width: > 0, Height: > 0 })
            {
                return named;
            }
        }

        return focused;
    }

    private void EnsureFocusMade()
    {
        if (!_lazy)
        {
            return;
        }

        foreach (var (w, ws) in Windows)
        {
            if (ws.Context.FocusCounts && w.Page is { } page && !page.FocusedElement.IsNull)
            {
                MakeFor(w, FocusTarget(page));
            }
        }
    }

    private void AddWindow(AppWindow w, AtspiNode root)
    {
        var page = w.Page!;
        var key = "w" + w.Window.Id;
        var frame = Make(key, root);
        var d = Make(key + "/doc", frame);
        var (tree, styles, snapshot) = MakeTree(page);
        FillFrame(w, frame, d, tree);
        var ctx = new Context(w, page, w.Screen.Size.Scale, key, w.Window.IsFocused || !_anyWindowFocused, styles);
        Windows[w] = new WindowState { Window = w, Context = ctx, Tree = tree, Frame = frame, Document = d, Snapshot = snapshot };
        // A modal dialog stays among the rest of the page and says it is modal (AT-SPI STATE_MODAL), as other toolkits do: taking the rest of the page
        // out of the tree destroyed the object a screen reader had focused, and it then said nothing of the dialog.
        if (!TryLazyChildren(tree.Root, d, default, ctx))
        {
            foreach (var child in tree.Root.Children)
            {
                AddAx(child, d, default, ctx);
            }
        }

        if (w.FindBarForAccessibility() is { } find)
        {
            Windows[w].HasFindBar = true;
            AddFindBar(find, key, frame, ctx.FocusCounts);
        }
    }

    // The accessibility tree of the page as it is shown, with the styles it was computed from (the window's own media features: a phone layout hides
    // what a desktop one shows) and, when the page follows a mutable document, the snapshot of it, so a later look can ask what changed since.
    private static (AccessibilityTree Tree, DocumentStyles Styles, RecursiveAI.OneHtml.Mutation.WorkingSnapshot? Snapshot) MakeTree(InteractivePage page)
    {
        var doc = page.Page.Document;
        var styles = DocumentStyles.Create(doc, StyleContext.Default.WithMedia(page.StyleContext.Media));
        var tree = AccessibilityTree.Build(doc, styles);
        RecursiveAI.OneHtml.Mutation.WorkingSnapshot? snapshot = null;
        if (page.MutableDocument is { } md && !page.HasPendingChanges)
        {
            var current = md.Snapshot();
            snapshot = ReferenceEquals(current.Document, doc) ? current : null;
        }

        return (tree, styles, snapshot);
    }

    private static void FillFrame(AppWindow w, AtspiNode frame, AtspiNode d, AccessibilityTree tree)
    {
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

        d.Window = w;
        d.Role = Atspi.DocumentWeb;
        d.RoleName = "document web";
        d.AriaRole = "document";
        d.Name = tree.Root.Name.Value;
        d.Interfaces = AtspiInterfaces.Component;
        d.Box = frame.Box;
        d.States = frame.States & ~(Atspi.Bit(Atspi.Active) | Atspi.Bit(Atspi.Resizable)) | Atspi.Bit(Atspi.Focusable);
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
                Focused = _findFocused = b;
            }
        }

        if (f.FocusedPart == 0 && focusCounts)
        {
            field.States |= Atspi.Bit(Atspi.Focused);
            Focused = _findFocused = field;
        }
    }

    internal sealed record Context(AppWindow Window, InteractivePage Page, float Scale, string Key, bool FocusCounts, DocumentStyles Styles);

    private void AddAx(AxNode ax, AtspiNode parent, Node parentDom, Context c)
    {
        if (IsHiddenPanel(ax, c))
        {
            return;
        }

        // A scroll container's marker group and buttons stand beside it in its parent's list: those ahead of it first, the rest after it.
        var parts = PartsOf(ax, c);
        if (parts is null)
        {
            AddAxOnly(ax, parent, parentDom, c);
            return;
        }

        foreach (var p in parts.Where(p => p.Before))
        {
            PlacePart(p, parent, c);
        }

        AddAxOnly(ax, parent, parentDom, c);
        foreach (var p in parts.Where(p => !p.Before))
        {
            PlacePart(p, parent, c);
        }
    }

    private void AddAxOnly(AxNode ax, AtspiNode parent, Node parentDom, Context c)
    {
        if (PassesThrough(ax))
        {
            AddChildren(ax, parent, parentDom, c);
            return;
        }

        if (ax.Kind == AxNodeKind.Text)
        {
            AddText(ax, parent, parentDom, c);
            return;
        }

        if (_patching)
        {
            PlaceElement(ax, parent, parentDom, c);
            return;
        }

        var n = Make(ElementKey(ax, c), parent);
        Fill(ax, n, parent, parentDom, c);
        if (!TryLazyChildren(ax, n, ax.DomNode, c))
        {
            AddChildren(ax, n, ax.DomNode, c);
        }
    }

    // The object's key outlives the snapshot it was made from: an element is named by its id, or by its tag and the stable handle of its node, so a
    // client's reference to it stays good while the element exists (document indexes shift whenever something is inserted before it).
    private static string ElementKey(AxNode ax, Context c)
    {
        var dom = ax.DomNode;
        return c.Key + "/" + (dom.Id.Length > 0 ? "#" + dom.Id : dom.LocalName + SourceKey(c.Window, dom).ToString(CultureInfo.InvariantCulture));
    }

    internal static ulong SourceKey(AppWindow w, Node dom) => SourceOf(w, dom).Key;

    private static RecursiveAI.OneHtml.Mutation.MutableNode SourceOf(AppWindow w, Node dom)
    {
        if (dom.IsNull || w.Page is not { } page)
        {
            return default;
        }

        try
        {
            return page.MutableNodeOf(dom);
        }
        catch (ArgumentException)
        {
            return default;
        }
    }

    /// <summary>Works out an element's object from its place in the accessibility tree and the page's present state: role, name, states, text, value and the rest, but not its children.</summary>
    private void Fill(AxNode ax, AtspiNode n, AtspiNode parent, Node parentDom, Context c)
    {
        ObjectsBuilt++;
        if (_patching)
        {
            _patchFilled.Add(n);
        }

        var dom = ax.DomNode;
        var role = PanelRole(ax, c) ?? ax.Role;
        var textControl = dom.LocalName is "input" or "textarea" && role is "textbox" or "searchbox" or "combobox" or "spinbutton" or "textarea";
        var st = ax.States;
        n.Window = c.Window;
        n.Dom = dom;
        n.Source = dom.IsNull ? default : c.Page.MutableNodeOf(dom);
        n.AriaRole = role;
        n.IsTextControl = textControl;
        (n.Role, n.RoleName) = RoleOf(role, ax, dom);
        n.Name = LiveName(ax, parentDom, c.Page);
        if (!dom.IsNull && (IsPickerInput(dom) || dom.LocalName == "select"))
        {
            // The engine gives these fields their name from the label and their value as the field shows it ("2026-03-14", "#336699"); a value
            // the field would not accept is left out, as a browser does. A select's value is its chosen option's label, which UI Automation's
            // Value pattern and NSAccessibility's value both carry for a combo box (the HTML-AAM mapping).
            n.FieldValue = st.Value ?? "";
        }

        n.Description = ax.Description.Value;
        if (textControl && !dom.IsNull)
        {
            // HTML-AAM: a non-empty placeholder wins over aria-placeholder.
            n.Placeholder = c.Page.GetAttribute(dom, "placeholder") is { Length: > 0 } ph ? ph : c.Page.GetAttribute(dom, "aria-placeholder") ?? "";
        }
        n.Interfaces = AtspiInterfaces.Component;
        n.Level = st.Level ?? 0;
        n.Url = st.Url;
        var window = c.Window;
        n.PositionSource = dom.IsNull ? null : () => Windows.TryGetValue(window, out var live) ? AxFor(live, n)?.States : null;
        if (!dom.IsNull)
        {
            _byDom[(c.Window, n.Source.Key)] = n;
        }

        if (!_patching && (ax.Relations.Count > 0 || ax.Name.RelatedElements.Count > 0 || ax.Description.RelatedElements.Count > 0))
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

        if (!dom.IsNull && c.FocusCounts && dom == FocusTarget(c.Page))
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
            n.BoxSource = () => BoxOf(n, dom, Windows.TryGetValue(c.Window, out var live) ? live.Context : c);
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
            // A range input's value is the page's, which the arrow keys and a drag change without touching the attribute.
            n.ValueNow = !dom.IsNull && dom.LocalName == "input" && string.Equals(dom.GetAttribute("type")?.Trim(), "range", StringComparison.OrdinalIgnoreCase)
                ? c.Page.GetRangeValue(dom) : now;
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
            n.RawRowSpan = n.RowSpan;
            n.RowSpanToEnd = SpanToEnd(c.Page, dom, "rowspan", "aria-rowspan");
            n.RawColumnSpan = n.ColumnSpan;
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

        // What can change while the document stays as it is: form state, the selection, a popover, and the focus.
        n.Volatile = textControl || n.IsEditingHost || chk is not null || IsPickerInput(dom) || dom.LocalName is "select" or "dialog" or "details" or "input" || ax.Role is "dialog" or "alertdialog"
            || PopoverInvokers.ShowingTarget(c.Page, dom) is not null;
        if (n.Volatile)
        {
            _volatile.Add(n);
        }
        else
        {
            _volatile.Remove(n);
        }
    }

    private bool _patching;

    // Where the page's layout puts an element now, in the window's pixels. The page sits inside the safe area on a phone, so its boxes are shifted by the
    // page's origin, which is where a client's tap or a screen reader's focus ring lands.
    private static (int X, int Y, int W, int H) BoxOf(AtspiNode n, Node built, Context c)
    {
        if (c.Window.IsClosed)
        {
            return default;
        }

        var (ox, oy) = (c.Window.Screen.OriginX, c.Window.Screen.OriginY);
        var dom = n.Source.IsNull ? built : c.Page.NodeOf(n.Source);
        if (dom.IsNull)
        {
            return default;
        }

        // An element in a canvas's fallback content has no box of its own: its bounds are the ring the canvas drew for it.
        if (c.Window.Screen.Components?.TryFocusRingBox(dom, out var ring) == true)
        {
            return ((int)Math.Round(ring.X * c.Scale) + ox, (int)Math.Round(ring.Y * c.Scale) + oy, (int)Math.Round(ring.Width * c.Scale), (int)Math.Round(ring.Height * c.Scale));
        }

        var r = c.Page.Layout.GetBoundingClientRect(dom);
        var box = ((int)Math.Round(r.X * c.Scale) + ox, (int)Math.Round(r.Y * c.Scale) + oy, (int)Math.Round(r.Width * c.Scale), (int)Math.Round(r.Height * c.Scale));

        // The options of a select that is not open have no box of their own (the list only lays out while it shows). A phone's accessibility
        // service wants somewhere to put a tap or a focus ring, so an option takes the box of what holds it, ending at the select.
        if (box.Item3 == 0 && box.Item4 == 0 && dom.LocalName is "option" or "optgroup" && n.Parent is { } parent && parent.Box.W > 0)
        {
            return parent.Box;
        }

        return box;
    }

    // The inputs a person fills in by choosing from a picker: dates and times, and colours.
    private static bool IsPickerInput(Node dom) =>
        dom.LocalName == "input" && dom.GetAttribute("type")?.Trim().ToLowerInvariant() is "date" or "time" or "datetime-local" or "month" or "week" or "color";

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

        // A text object is named by its place among its parent's objects, so replacing a text node by another (as setting an element's text does) is a
        // change of the text object, not a new object.
        var n = Make(parent.Key + "/t" + parent.Children.Count.ToString(CultureInfo.InvariantCulture), parent);
        FillText(ax, n, parent, parentDom, c, text);
    }

    private void FillText(AxNode ax, AtspiNode n, AtspiNode parent, Node parentDom, Context c, string text)
    {
        ObjectsBuilt++;
        if (_patching)
        {
            _patchFilled.Add(n);
        }

        n.Window = c.Window;
        n.Source = SourceOf(c.Window, ax.DomNode);
        if (!n.Source.IsNull)
        {
            _byDom[(c.Window, n.Source.Key)] = n;
        }

        n.Role = Atspi.Static;
        n.RoleName = "static";
        n.AriaRole = "StaticText";
        n.Name = text;
        n.Text = text;
        n.Interfaces = AtspiInterfaces.Component | AtspiInterfaces.Text;
        n.States = Atspi.Bit(Atspi.Visible) | Atspi.Bit(Atspi.Showing) | Atspi.Bit(Atspi.Enabled) | Atspi.Bit(Atspi.Sensitive) | Atspi.Bit(Atspi.MultiLine);
        n.BoxSource = () => n.Parent?.Box ?? default;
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
