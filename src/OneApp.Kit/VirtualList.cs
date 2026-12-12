using System.Globalization;
using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A scrolling list of any number of rows that builds only the rows on screen, a few more on each side, and a row that has focus inside it. Scrolling a
/// hundred thousand rows costs what scrolling thirty does.
/// </summary>
/// <remarks>
/// <para>The data lives in a <see cref="VirtualListModel"/> (or <see cref="VirtualListModel{T}"/> over a list), and each row is a component the
/// <see cref="ItemTemplate"/> creates when the row comes into view and the list disposes when it leaves, so a row's own state does not survive scrolling away: keep state worth
/// keeping in the model, the selection included. Rows are placed by arithmetic from <see cref="RowHeight"/>; with <see cref="Variable"/> they start from that estimate and take the
/// height they are measured at, and the list keeps the rows on screen where they are when a measurement above them changes the offsets.</para>
/// <para>With <see cref="VirtualListModel.Selection"/> set the list is a <c>listbox</c> whose rows are <c>option</c>s and it handles the keys itself (Up, Down, Page Up, Page Down, Home, End, Space, Enter,
/// Ctrl+A); the row the keys are on is named by <c>aria-activedescendant</c> and drawn with the focus ring, and it stays where it is while its row is recycled. Without selection it is a
/// <c>list</c> of <c>listitem</c>s and the platform scrolls it. Every row says its place and the list's size (<c>aria-posinset</c>, <c>aria-setsize</c>), so assistive technology announces the true length.</para>
/// <para>The list needs a height: <see cref="Height"/> (24 rem unless set), or <c>100%</c> inside a box that has one. The row count that is built is capped at 400, so a list with no height does not build its whole data. All members are for the UI thread.</para>
/// </remarks>
public partial class VirtualList
{
    private const int MaxRendered = 400;
    private static int s_next;

    private readonly string _id = "vl" + Interlocked.Increment(ref s_next).ToString(CultureInfo.InvariantCulture);
    private readonly ElementRef _viewport = new();
    private readonly ElementRef _root = new();
    private VirtualListModel? _subscribed;
    private RowLayout _layout = new(false, 36, 0);
    private Dictionary<object, VirtualRowView> _live = [];
    private List<VirtualRowView> _rows = [];
    private bool _dirty = true;
    private bool _mounted;
    private double _scrollTop;
    private double _clientHeight = 600;
    private double _scrollLeft;
    private double _barWidth;
    private readonly List<VirtualRow> _unmeasured = [];
    private int _pinned = -1;
    private int _generation;
    private bool _sized;
    private int _direction;
    private int _lastFirst;
    private int _windowLo = -1;
    private int _windowHi = -2;
    private (int Index, ScrollAlignment Align)? _pendingScroll;

    /// <summary>What the list shows. Required.</summary>
    [Param(Required = true)]
    public partial VirtualListModel Model { get; set; }

    /// <summary>
    /// Creates the component of a row's content from its index, called as the row comes into view. The component fills the row's width and, when the list has
    /// a fixed <see cref="RowHeight"/>, its height. Required.
    /// </summary>
    [Param]
    public partial Func<int, Component>? ItemTemplate { get; set; }

    /// <summary>The height of a row in CSS pixels, or with <see cref="Variable"/> the height assumed for a row that has not been measured. The default is 36.</summary>
    [Param]
    public partial double RowHeight { get; set; }

    /// <summary>True to measure each row as it is built, for rows whose height depends on their content. Rows that were never shown count as <see cref="RowHeight"/>, so the scroll bar's size settles as rows are met.</summary>
    [Param]
    public partial bool Variable { get; set; }

    /// <summary>How many rows are always built beyond each edge of the view, so a short scroll finds them ready; while the list is scrolled it builds further ahead in the direction of travel. The default is 6.</summary>
    [Param]
    public partial int Overscan { get; set; }

    /// <summary>The height of the list as a CSS length (<c>24rem</c> by default, <c>100%</c> to fill the box it is in).</summary>
    [Param]
    public partial string? Height { get; set; }

    /// <summary>The width of the list as a CSS length; null for the width the layout gives it.</summary>
    [Param]
    public partial string? Width { get; set; }

    /// <summary>Whether the list has a 1 px border and rounded corners.</summary>
    [Param]
    public partial bool Bordered { get; set; }

    /// <summary>The accessible name of the list; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The height in CSS pixels of the content in the <c>header</c> slot, which stays at the top while the rows scroll under it; 0 (the default) for no header.</summary>
    [Param]
    public partial double HeaderHeight { get; set; }

    /// <summary>A CSS length the rows are at least as wide as; the list scrolls sideways when it is wider than the space it has. Null for none.</summary>
    [Param]
    public partial string? MinWidth { get; set; }

    /// <summary>What the list is to assistive technology: a <c>list</c> or <c>listbox</c> of rows (the default) or a <c>grid</c> whose rows are <c>row</c>s, which a <see cref="DataTable"/> fills with cells.</summary>
    [Param]
    public partial VirtualListKind Kind { get; set; }

    /// <summary>Whether a row is tinted under the pointer even when the list is not selectable. Selectable lists always are.</summary>
    [Param]
    public partial bool Highlight { get; set; }

    /// <summary>The rows are built on the first read after any change; this counts the changes, so the page reads them again.</summary>
    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a list over an empty model.</summary>
    public VirtualList()
    {
        Model = new VirtualListModel();
        RowHeight = 36;
        Overscan = 6;
        Height = "24rem";
    }

    private ElementRef Viewport => _viewport;

    private ElementRef Root => _root;

    private IReadOnlyList<VirtualRowView> Rows
    {
        get
        {
            Refresh();
            return _rows;
        }
    }

    private string TotalPx
    {
        get
        {
            Refresh();
            return Px(_layout.Total);
        }
    }

    private int SetSize => Model.Count;

    private string Id => _id;

    private bool IsGrid => Kind == VirtualListKind.Grid;

    private string ListRole => IsGrid ? "grid" : Model.Selection == ListSelection.None ? "list" : "listbox";

    private string RowRole => IsGrid ? "row" : Model.Selection == ListSelection.None ? "listitem" : "option";

    private string? RowCount => IsGrid ? (Model.Count + (HasHeader ? 1 : 0)).ToString(CultureInfo.InvariantCulture) : null;

    private string? Multiselectable => Model.Selection == ListSelection.Many ? "true" : null;

    private string? ActiveDescendant
    {
        get
        {
            Refresh();
            int a = Model.ActiveIndex;
            return Model.Selection != ListSelection.None && a >= 0 && _live.Count != 0 && a >= _windowLo && a <= _windowHi ? RowId(a) : null;
        }
    }

    private string HeaderStyleHeight => Px(HeaderHeight);

    private string HeaderId => _id + "-header";

    private string? OwnedHeader => HasHeader && IsGrid ? HeaderId : null;

    private string BarPx
    {
        get
        {
            _ = Revision;
            return Px(_barWidth);
        }
    }

    private string ShiftPx
    {
        get
        {
            _ = Revision;
            return Px(-_scrollLeft);
        }
    }

    private bool HasHeader => HeaderHeight > 0;

    private string RowId(int index) => _id + "-" + index.ToString(CultureInfo.InvariantCulture);

    private static string Px(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture) + "px";

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _mounted = true;
        if (!ReadViewport())
        {
            // The page has not been laid out yet (a native window lays out after its first frame): ask again shortly.
            RetryRead(10);
        }

        MarkDirty();
        if (_pendingScroll is { } p)
        {
            _pendingScroll = null;
            ScrollRequested(p.Index, p.Align);
        }
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        _mounted = false;
        Unsubscribe();
    }

    private void Subscribe()
    {
        if (ReferenceEquals(_subscribed, Model))
        {
            return;
        }

        Unsubscribe();
        _subscribed = Model;
        _subscribed.Changed += ModelChanged;
        _subscribed.SelectionChanged += SelectionChanged;
        _subscribed.ScrollRequested += ScrollRequested;
        _layout = new RowLayout(Variable, Math.Max(1, RowHeight), Model.Count);
        _live.Clear();
        _windowLo = -1;
        _windowHi = -2;
        _dirty = true;
    }

    private void Unsubscribe()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= ModelChanged;
            _subscribed.SelectionChanged -= SelectionChanged;
            _subscribed.ScrollRequested -= ScrollRequested;
            _subscribed = null;
        }
    }

    private void Refresh()
    {
        Subscribe();
        if (_layout.Variable != Variable || _layout.Estimate != Math.Max(1, RowHeight) || _layout.Count != Model.Count)
        {
            _layout = new RowLayout(Variable, Math.Max(1, RowHeight), Model.Count);
            _live.Clear();
            _dirty = true;
        }

        if (_dirty)
        {
            Rebuild();
        }
    }

    private void MarkDirty()
    {
        _dirty = true;
        Revision++;
    }

    private double ViewHeight => Math.Max(1, _clientHeight);

    // The rows that must be built: the visible ones and Overscan beyond each edge. Also publishes what is visible to the model.
    private (int Lo, int Hi) ComputeWindow(bool ahead = false)
    {
        int n = _layout.Count;
        if (n == 0)
        {
            return (0, -1);
        }

        double view = ViewHeight;
        int first = _layout.IndexAt(_scrollTop);
        int last = _layout.IndexAt(_scrollTop + view - 0.01);
        Model.FirstVisible = first;
        Model.LastVisible = last;
        int over = Math.Max(0, Overscan);
        int lo = Math.Max(0, first - over);
        int hi = Math.Min(n - 1, last + over);
        if (hi - lo + 1 > MaxRendered)
        {
            hi = lo + MaxRendered - 1;
        }

        if (ahead && _direction != 0)
        {
            // Build a couple of screens further in the direction of travel, so the rows that scrolling meets next already exist: while they do, a wheel step moves
            // the scroll offset and nothing else, and the page scrolls the pixels it has instead of laying out new rows.
            int extra = Math.Max(over * 4, (last - first + 1) * 2);
            if (_direction > 0)
            {
                hi = Math.Min(n - 1, Math.Min(hi + extra, lo + MaxRendered - 1));
            }
            else
            {
                lo = Math.Max(Math.Max(0, hi - MaxRendered + 1), lo - extra);
            }
        }

        return (lo, hi);
    }

    private void Rebuild()
    {
        _dirty = false;
        (int lo, int hi) = ComputeWindow(ahead: true);
        _windowLo = lo;
        _windowHi = hi;
        VirtualListModel m = Model;
        Func<int, Component>? template = ItemTemplate;
        int pinned = _pinned >= 0 && _pinned < _layout.Count && (_pinned < lo || _pinned > hi) ? _pinned : -1;
        var rows = new List<VirtualRowView>(Math.Max(0, hi - lo + 2));
        var live = new Dictionary<object, VirtualRowView>(rows.Capacity);
        double? fixedHeight = _layout.Variable ? null : _layout.Estimate;
        double bottom = 0;
        int active = m.ActiveIndex;
        var mode = new VirtualRowMode(RowRole, m.Count, m.Selection != ListSelection.None, Highlight || m.Selection != ListSelection.None, IsGrid, HasHeader ? 1 : 0);
        if (pinned >= 0 && pinned < lo)
        {
            AddRow(pinned);
        }

        for (int i = lo; i <= hi; i++)
        {
            AddRow(i);
        }

        if (pinned > hi)
        {
            AddRow(pinned);
        }

        void AddRow(int i)
        {
            object key = m.KeyOf(i);
            Component content;
            int generation;
            if (_live.TryGetValue(key, out VirtualRowView? old))
            {
                content = old.Content;
                generation = old.Generation;
            }
            else
            {
                content = template?.Invoke(i) ?? new RowContent();
                generation = ++_generation;
            }

            double top = _layout.Offset(i);
            var view = new VirtualRowView(key, i, top, fixedHeight, content, m.IsSelected(i), i == active, generation, mode, fixedHeight is null ? 0 : top - bottom);
            bottom = top + (fixedHeight ?? 0);
            live[key] = view;
            rows.Add(view);
        }

        m.RenderedCount = rows.Count;
        _live = live;
        _rows = rows;
    }

    private void RetryRead(int attempts)
    {
        if (attempts <= 0)
        {
            return;
        }

        if (!Context.HasScheduler)
        {
            return;
        }

        SetTimeout(TimeSpan.FromMilliseconds(30), () =>
        {
            if (ReadViewport())
            {
                UpdateWindow();
            }
            else
            {
                RetryRead(attempts - 1);
            }
        });
    }

    private bool ReadViewport()
    {
        if (!_mounted || !_viewport.IsBound)
        {
            return false;
        }

        if (_viewport.GetScrollMetrics() is { } sm)
        {
            if (!_sized)
            {
                // The first real height replaces the guess the first window was built from.
                _sized = true;
                MarkDirty();
            }

            _scrollTop = sm.ScrollTop;
            _clientHeight = sm.ClientHeight > 0 ? sm.ClientHeight : _clientHeight;
            if (HasHeader && _viewport.GetBoundingClientRect() is { } box)
            {
                // What the viewport's box has over its client area is the vertical scroll bar (and, with a border, nothing: the border is the list's).
                double bar = Math.Max(0, box.Width - sm.ClientWidth);
                if (bar != _barWidth || sm.ScrollLeft != _scrollLeft)
                {
                    _barWidth = bar;
                    _scrollLeft = sm.ScrollLeft;
                    MarkDirty();
                }
            }

            return true;
        }

        return false;
    }

    // The list element is what takes the focus (it carries the role and names the active row); a click in the scrolling box lands here first.
    private void ViewportFocused() => _root.Focus();

    private void Scrolled()
    {
        ReadViewport();
        UpdateWindow();
    }

    private void Resized() => Scrolled();

    private void UpdateWindow()
    {
        (int lo, int hi) = ComputeWindow();
        int first = Model.FirstVisible;
        if (first != _lastFirst)
        {
            _direction = first > _lastFirst ? 1 : -1;
            _lastFirst = first;
        }

        // The built rows may reach further than the minimum; only a view that has outrun them needs a new window.
        if (_dirty || lo < _windowLo || hi > _windowHi)
        {
            MarkDirty();
        }
    }

    // The data changed. Rows after the change are stale when rows are identified by position; with keys they keep their content and only move.
    private void ModelChanged(VirtualListChange change)
    {
        // The row on screen that must stay put: the first visible one, and how far its top is above the view's.
        int anchor = _layout.Count == 0 ? -1 : _layout.IndexAt(_scrollTop);
        double within = anchor >= 0 ? _scrollTop - _layout.Offset(anchor) : 0;
        int anchorAfter = anchor;
        bool keyed = Model.Key is not null;
        switch (change.Kind)
        {
            case VirtualListChangeKind.Reset:
                _layout = new RowLayout(Variable, Math.Max(1, RowHeight), change.Count);
                if (!keyed)
                {
                    _live.Clear();
                }

                anchorAfter = -1;
                if (change.Count == 0 || _scrollTop > _layout.Total)
                {
                    _scrollTop = 0;
                }

                break;
            case VirtualListChangeKind.Inserted:
                _layout.Insert(change.Index, change.Count);
                if (!keyed)
                {
                    DropFrom(change.Index);
                }

                if (anchor >= 0 && change.Index <= anchor && _scrollTop > 0)
                {
                    anchorAfter = anchor + change.Count;
                }
                else
                {
                    anchorAfter = -1;
                }

                break;
            case VirtualListChangeKind.Removed:
                _layout.Remove(change.Index, change.Count);
                if (!keyed)
                {
                    DropFrom(change.Index);
                }

                if (anchor >= 0 && change.Index + change.Count <= anchor && _scrollTop > 0)
                {
                    anchorAfter = anchor - change.Count;
                }
                else
                {
                    anchorAfter = -1;
                }

                break;
            case VirtualListChangeKind.Replaced:
                _layout.Forget(change.Index, change.Count);
                DropRange(change.Index, change.Count);
                anchorAfter = -1;
                break;
            default:
                _live.Clear();
                anchorAfter = -1;
                break;
        }

        if (anchorAfter >= 0 && anchorAfter < _layout.Count && anchorAfter != anchor)
        {
            _scrollTop = _layout.Offset(anchorAfter) + within;
            SettleScroll();
        }
        else
        {
            double max = Math.Max(0, _layout.Total - ViewHeight);
            if (_scrollTop > max)
            {
                _scrollTop = max;
                SettleScroll();
            }
        }

        MarkDirty();
    }

    private void SelectionChanged()
    {
        if (_mounted)
        {
            MarkDirty();
        }
        else
        {
            _dirty = true;
        }
    }

    private void DropFrom(int index)
    {
        List<object>? gone = null;
        foreach (KeyValuePair<object, VirtualRowView> kv in _live)
        {
            if (kv.Value.Index >= index)
            {
                (gone ??= []).Add(kv.Key);
            }
        }

        if (gone is not null)
        {
            foreach (object k in gone)
            {
                _live.Remove(k);
            }
        }
    }

    private void DropRange(int index, int count)
    {
        List<object>? gone = null;
        foreach (KeyValuePair<object, VirtualRowView> kv in _live)
        {
            if (kv.Value.Index >= index && kv.Value.Index < index + count)
            {
                (gone ??= []).Add(kv.Key);
            }
        }

        if (gone is not null)
        {
            foreach (object k in gone)
            {
                _live.Remove(k);
            }
        }
    }

    // Moves the viewport to the scroll position this component has decided on, once the commit that resizes the content has been applied.
    private void SettleScroll()
    {
        if (!_mounted)
        {
            return;
        }

        double target = _scrollTop;
        Context.AfterCommit(() =>
        {
            if (_mounted && _viewport.IsBound)
            {
                _viewport.ScrollTo(null, target, ScrollBehavior.Instant);
            }
        });
    }

    private void ScrollRequested(int index, ScrollAlignment align)
    {
        Refresh();
        ReadViewport();
        if (!_mounted)
        {
            _pendingScroll = (index, align);
            return;
        }

        if ((uint)index >= (uint)_layout.Count)
        {
            return;
        }

        double top = _layout.Offset(index);
        double height = _layout.Height(index);
        double view = ViewHeight;
        double target = align switch
        {
            ScrollAlignment.Start => top,
            ScrollAlignment.Center => top - ((view - height) / 2),
            ScrollAlignment.End => top + height - view,
            _ => top < _scrollTop ? top : (top + height > _scrollTop + view ? top + height - view : _scrollTop),
        };
        target = Math.Clamp(target, 0, Math.Max(0, _layout.Total - view));
        if (index == _layout.Count - 1 && align is ScrollAlignment.End or ScrollAlignment.Nearest && target + view >= _layout.Total - 2)
        {
            // The last row goes flush with the end whatever rounding the platform does to the box's height; the box clamps the request.
            target = _layout.Total;
        }

        if (target != _scrollTop)
        {
            _scrollTop = target;
            MarkDirty();
            SettleScroll();
        }
    }

    // A row built in variable mode reports its height once it is in the page.
    internal void RowMeasured(int index, double height)
    {
        double delta = _layout.Measure(index, height);
        if (delta == 0)
        {
            return;
        }

        // A row above the first visible one changed height: the rows on screen would slide, so scroll by the same amount.
        int first = _layout.IndexAt(_scrollTop);
        if (index < first && _scrollTop > 0)
        {
            _scrollTop += delta;
            MarkDirty();
            SettleScroll();
        }
        else
        {
            MarkDirty();
        }
    }

    // Rows that were not laid out when they were built (the first frame of a native window) wait here and are measured in one go.
    internal void RowUnmeasured(VirtualRow row)
    {
        _unmeasured.Add(row);
        if (_unmeasured.Count == 1)
        {
            RetryMeasure(20);
        }
    }

    internal void RowGone(VirtualRow row) => _unmeasured.Remove(row);

    private void RetryMeasure(int attempts)
    {
        if (!Context.HasScheduler)
        {
            return;
        }

        SetTimeout(TimeSpan.FromMilliseconds(16), () =>
        {
            // Measuring changes the layout, which builds and disposes rows, which changes this list: walk a copy.
            foreach (VirtualRow row in _unmeasured.ToArray())
            {
                if (_unmeasured.Contains(row) && row.TryMeasure())
                {
                    _unmeasured.Remove(row);
                }
            }

            if (_unmeasured.Count != 0 && attempts > 1)
            {
                RetryMeasure(attempts - 1);
            }
            else
            {
                _unmeasured.Clear();
            }
        });
    }

    internal void RowFocusIn(int index) => _pinned = index;

    internal void RowFocusOut(int index)
    {
        if (_pinned == index)
        {
            _pinned = -1;
        }
    }

    internal void RowPicked(int index, EventModifiers modifiers)
    {
        VirtualListModel m = Model;
        if (m.Selection == ListSelection.None || (uint)index >= (uint)m.Count)
        {
            return;
        }

        bool multi = m.Selection == ListSelection.Many;
        if (multi && (modifiers & EventModifiers.Shift) != 0)
        {
            m.SelectRange(index);
        }
        else if ((modifiers & (EventModifiers.Control | EventModifiers.Meta)) != 0)
        {
            m.Toggle(index);
        }
        else
        {
            m.Select(index);
        }
    }

    internal void RowActivated(int index) => Model.Activate(index);

    private void Keys(KeyboardEvent e)
    {
        VirtualListModel m = Model;
        if ((e.Modifiers & (EventModifiers.Alt | EventModifiers.Meta | EventModifiers.Control)) != 0 && m.Selection == ListSelection.None)
        {
            return;
        }

        if (m.Selection == ListSelection.None)
        {
            // The list has the focus, not the scrolling box, so the keys that scroll a box are done here: a row, a page, the ends.
            double step = _layout.Estimate;
            double pageStep = Math.Max(step, ViewHeight - step);
            double? by = e.Key switch { "ArrowDown" => step, "ArrowUp" => -step, "PageDown" => pageStep, "PageUp" => -pageStep, _ => null };
            if (by is { } dy && _viewport.IsBound)
            {
                e.PreventDefault();
                _viewport.ScrollBy(0, dy, ScrollBehavior.Instant);
            }
            else if (e.Key is "Home" or "End" && _viewport.IsBound)
            {
                e.PreventDefault();
                _viewport.ScrollTo(null, e.Key == "Home" ? 0 : _layout.Total, ScrollBehavior.Instant);
            }

            return;
        }

        if (m.Count == 0 || (e.Modifiers & (EventModifiers.Alt | EventModifiers.Meta)) != 0)
        {
            return;
        }

        ReadViewport();
        bool shift = (e.Modifiers & EventModifiers.Shift) != 0;
        bool ctrl = (e.Modifiers & EventModifiers.Control) != 0;
        int last = m.Count - 1;
        int active = m.ActiveIndex;
        int page = Math.Max(1, (int)Math.Floor(ViewHeight / Math.Max(1, _layout.Estimate)) - 1);
        int target;
        switch (e.Key)
        {
            case "ArrowDown":
                target = active < 0 ? 0 : Math.Min(last, active + 1);
                break;
            case "ArrowUp":
                target = active < 0 ? 0 : Math.Max(0, active - 1);
                break;
            case "PageDown":
                target = active < 0 ? 0 : Math.Min(last, active + page);
                break;
            case "PageUp":
                target = active < 0 ? 0 : Math.Max(0, active - page);
                break;
            case "Home":
                target = 0;
                break;
            case "End":
                target = last;
                break;
            case " ":
                e.PreventDefault();
                if (active >= 0)
                {
                    if (m.Selection == ListSelection.Many && !shift)
                    {
                        m.Toggle(active);
                    }
                    else
                    {
                        m.Select(active);
                    }
                }

                return;
            case "Enter":
                e.PreventDefault();
                if (active >= 0)
                {
                    m.Select(active, add: m.Selection == ListSelection.Many && ctrl);
                    m.Activate(active);
                }

                return;
            case "a" or "A" when ctrl && m.Selection == ListSelection.Many:
                e.PreventDefault();
                m.SelectAll();
                return;
            case "Escape":
                return;
            default:
                return;
        }

        e.PreventDefault();
        if (shift && m.Selection == ListSelection.Many)
        {
            if (active < 0)
            {
                m.Select(target);
            }
            else
            {
                m.SelectRange(target);
            }
        }
        else if (m.Selection == ListSelection.One)
        {
            m.Select(target);
        }
        else
        {
            m.SetActive(target);
        }

        ScrollRequested(target, ScrollAlignment.Nearest);
    }
}

/// <summary>What one row of a <see cref="VirtualList"/> needs on screen. It is a value, so a row whose view did not change is left alone.</summary>
/// <param name="Key">The row's identity.</param>
/// <param name="Index">The row's index.</param>
/// <param name="Top">The row's top, in CSS pixels from the top of the rows.</param>
/// <param name="Height">The row's fixed height, or null when the row is as tall as its content.</param>
/// <param name="Content">The row's content.</param>
/// <param name="Selected">Whether the row is selected.</param>
/// <param name="Active">Whether the keys are on the row.</param>
/// <param name="Mode">What the list as a whole says about its rows; part of the view so a change of mode, or of the row count, reaches rows that were otherwise left alone.</param>
/// <param name="Generation">Counts how often the row's content was created, so changed content replaces the row.</param>
/// <param name="Gap">For rows of a fixed height, which sit one after the other in the page's normal flow: the space above the row, from the bottom of the row built before it (from the top of the rows for the first). Unused when the row is positioned by <paramref name="Top"/>.</param>
internal sealed record VirtualRowView(object Key, int Index, double Top, double? Height, Component Content, bool Selected, bool Active, int Generation, VirtualRowMode Mode, double Gap = 0)
{
    /// <summary>What the list's keyed block tells rows apart by: the row's key and which build of its content this is, so rebuilt content is a new row.</summary>
    public (object Key, int Generation) Identity => (Key, Generation);
}

/// <summary>The accessible structure of a <see cref="VirtualList"/>.</summary>
public enum VirtualListKind
{
    /// <summary>A list (or listbox) of rows.</summary>
    List,

    /// <summary>A grid of rows of cells, as <see cref="DataTable"/> builds.</summary>
    Grid,
}

/// <summary>How a list presents its rows to assistive technology and the pointer; part of <see cref="VirtualRowView"/>.</summary>
/// <param name="Role">The ARIA role of a row.</param>
/// <param name="SetSize">The number of rows in the list.</param>
/// <param name="Selectable">Whether rows are selectable.</param>
/// <param name="Hoverable">Whether rows are tinted under the pointer.</param>
/// <param name="Grid">Whether the rows are those of a grid.</param>
/// <param name="HeaderRows">The number of heading rows above the rows in a grid.</param>
internal sealed record VirtualRowMode(string Role, int SetSize, bool Selectable, bool Hoverable, bool Grid, int HeaderRows);
