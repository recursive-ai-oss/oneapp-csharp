namespace OneApp.Kit;

/// <summary>
/// The shared state of one <see cref="ResizablePanelGroup"/>: the size of each panel as a percentage of the group, and the drag in progress. The app creates
/// one and passes it as <c>Model</c> to the group, every <see cref="ResizablePanel"/> and every <see cref="ResizableHandle"/>. Read <see cref="Sizes"/> to save
/// the layout and set it to restore one.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class ResizableModel
{
    private static int s_next;
    private readonly int _uid = Interlocked.Increment(ref s_next);
    private readonly List<ResizablePanel> _panels = [];
    private double[]? _saved;
    private double[] _sizes = [];
    private int _handles;
    private int _dragHandle = -1;
    private double _dragStart;
    private double _dragExtent;
    private double[] _dragSizes = [];

    /// <summary>Raised after any panel's size changes.</summary>
    public event Action? Changed;

    /// <summary>The axis the panels are laid along: <see cref="Orientation.Horizontal"/> puts them side by side.</summary>
    public Orientation Orientation { get; set; }

    /// <summary>How far an arrow key moves a handle, in percent of the group. Default 5.</summary>
    public double KeyboardStep { get; set; } = 5;

    /// <summary>The element the pointer positions are measured against; the group sets it.</summary>
    internal OneUI.Components.ElementRef? Root { get; set; }

    /// <summary>The panels' sizes in percent, in document order; they add up to 100. Setting it applies the sizes (scaled to 100, clamped to each panel's limits) once all panels exist.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public IReadOnlyList<double> Sizes
    {
        get => _sizes;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _saved = [.. value];
            _sizes = [];
            Changed?.Invoke();
        }
    }

    /// <summary>Whether a handle is being dragged.</summary>
    public bool Dragging => _dragHandle >= 0;

    internal int AddPanel(ResizablePanel panel)
    {
        _panels.Add(panel);
        _sizes = [];

        // Panels already drawn (this one included, whose first draw came before it registered) were sized for fewer panels.
        Changed?.Invoke();
        return _panels.Count - 1;
    }

    internal void RemovePanel(ResizablePanel panel)
    {
        _panels.Remove(panel);
        _sizes = [];
        _saved = null;
        _handles = 0;
        Changed?.Invoke();
    }

    internal int AddHandle()
    {
        int index = _handles++;
        Changed?.Invoke();
        return index;
    }

    internal void RemoveHandle() => _handles = Math.Max(0, _handles - 1);

    /// <summary>Sizes are worked out when the first panel asks, after every panel has registered (they all mount before the first read).</summary>
    internal double SizeOf(int index)
    {
        if (_sizes.Length != _panels.Count)
        {
            Settle();
        }

        return index >= 0 && index < _sizes.Length ? _sizes[index] : 0;
    }

    internal double MinOf(int handle) => handle >= 0 && handle < _panels.Count ? _panels[handle].MinSize : 0;

    internal double MaxOf(int handle) => handle >= 0 && handle < _panels.Count ? _panels[handle].MaxSize : 100;

    internal int PanelCount => _panels.Count;

    private void Settle()
    {
        int n = _panels.Count;
        if (n == 0)
        {
            _sizes = [];
            return;
        }

        if (_saved is { } saved && saved.Length == n)
        {
            _sizes = [.. saved];
            Normalise();
            return;
        }

        var sizes = new double[n];
        double fixedTotal = 0;
        int free = 0;
        for (int i = 0; i < n; i++)
        {
            if (_panels[i].DefaultSize is { } d && d > 0)
            {
                sizes[i] = d;
                fixedTotal += d;
            }
            else
            {
                free++;
            }
        }

        if (free > 0)
        {
            double each = Math.Max(0, 100 - fixedTotal) / free;
            for (int i = 0; i < n; i++)
            {
                if (sizes[i] == 0)
                {
                    sizes[i] = each;
                }
            }
        }

        _sizes = sizes;
        Normalise();
    }

    private void Normalise()
    {
        double total = 0;
        foreach (double s in _sizes)
        {
            total += s;
        }

        if (total <= 0)
        {
            return;
        }

        for (int i = 0; i < _sizes.Length; i++)
        {
            _sizes[i] = Math.Clamp(_sizes[i] * 100 / total, _panels[i].MinSize, _panels[i].MaxSize);
        }

        // Clamping can leave a remainder; give it to the last panel that can take it.
        double rest = 100 - _sizes.Sum();
        for (int i = _sizes.Length - 1; i >= 0 && Math.Abs(rest) > 1e-9; i--)
        {
            double next = Math.Clamp(_sizes[i] + rest, _panels[i].MinSize, _panels[i].MaxSize);
            rest -= next - _sizes[i];
            _sizes[i] = next;
        }
    }

    /// <summary>Moves the boundary after panel <paramref name="handle"/> by <paramref name="delta"/> percent, limited by both panels' minimum and maximum sizes.</summary>
    /// <param name="handle">The index of the handle: 0 is between the first and second panel.</param>
    /// <param name="delta">Percent of the group; positive grows the panel before the handle.</param>
    /// <returns>Whether any size changed.</returns>
    public bool Resize(int handle, double delta)
    {
        EnsureSized();
        return ResizeFrom(_sizes, handle, delta);
    }

    private void EnsureSized()
    {
        if (_sizes.Length != _panels.Count)
        {
            Settle();
        }
    }

    private bool ResizeFrom(double[] from, int handle, double delta)
    {
        if (handle < 0 || handle + 1 >= _panels.Count || from.Length != _panels.Count)
        {
            return false;
        }

        ResizablePanel a = _panels[handle], b = _panels[handle + 1];
        double sum = from[handle] + from[handle + 1];
        double lo = Math.Max(a.MinSize, sum - b.MaxSize);
        double hi = Math.Min(a.MaxSize, sum - b.MinSize);
        if (hi < lo)
        {
            return false;
        }

        double next = Math.Clamp(from[handle] + delta, lo, hi);
        if (_sizes.Length != from.Length)
        {
            _sizes = [.. from];
        }

        if (Math.Abs(next - _sizes[handle]) < 1e-9)
        {
            return false;
        }

        _sizes[handle] = next;
        _sizes[handle + 1] = sum - next;
        Changed?.Invoke();
        return true;
    }

    internal void BeginDrag(int handle, double position)
    {
        EnsureSized();
        _dragHandle = handle;
        _dragStart = position;
        _dragSizes = [.. _sizes];
        _dragExtent = 0;
        if (Root is { IsBound: true } root && root.GetBoundingClientRect() is { } box)
        {
            _dragExtent = Orientation == Orientation.Vertical ? box.Height : box.Width;
        }

        Changed?.Invoke();
    }

    internal void Drag(double position)
    {
        if (_dragHandle >= 0 && _dragExtent > 0)
        {
            ResizeFrom(_dragSizes, _dragHandle, (position - _dragStart) * 100 / _dragExtent);
        }
    }

    internal void EndDrag()
    {
        if (_dragHandle >= 0)
        {
            _dragHandle = -1;
            Changed?.Invoke();
        }
    }

    internal string PanelId(int index) => index >= 0 && index < _panels.Count ? _panels[index].PanelElementId : GeneratedPanelId(index);

    internal string GeneratedPanelId(int index) => "rp" + _uid.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-panel-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
