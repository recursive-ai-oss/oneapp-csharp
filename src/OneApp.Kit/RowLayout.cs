namespace OneApp.Kit;

/// <summary>
/// Where each row of a virtual list starts. Rows of one height are plain arithmetic. Rows of measured height start from an estimate and keep a Fenwick tree
/// of how far each measured row differs from it, so the offset of any row and the row at any offset are found in O(log n) however many rows there are, and
/// one measurement is O(log n) too.
/// </summary>
internal sealed class RowLayout
{
    private readonly bool _variable;
    private readonly double _estimate;
    private int _count;
    private double[] _delta = [];  // measured height minus the estimate, per row (0 when unmeasured)
    private bool[] _measured = [];
    private double[] _tree = [];   // Fenwick tree over _delta, 1-based

    public RowLayout(bool variable, double estimate, int count)
    {
        _variable = variable;
        _estimate = estimate;
        Reset(count);
    }

    public int Count => _count;

    public double Estimate => _estimate;

    public bool Variable => _variable;

    public double Total => Offset(_count);

    public void Reset(int count)
    {
        _count = count;
        if (_variable)
        {
            _delta = new double[count];
            _measured = new bool[count];
            _tree = new double[count + 1];
        }
    }

    public double Height(int index) => _variable && _measured[index] ? _estimate + _delta[index] : _estimate;

    public bool IsMeasured(int index) => _variable && _measured[index];

    /// <summary>The y of the top of row <paramref name="index"/>; <c>Offset(Count)</c> is the total height.</summary>
    public double Offset(int index)
    {
        double y = index * _estimate;
        if (_variable)
        {
            for (int i = index; i > 0; i -= i & -i)
            {
                y += _tree[i];
            }
        }

        return y;
    }

    /// <summary>The row that contains <paramref name="y"/>, clamped to the rows (-1 when there are none).</summary>
    public int IndexAt(double y)
    {
        if (_count == 0)
        {
            return -1;
        }

        if (!_variable)
        {
            return (int)Math.Clamp(Math.Floor(y / _estimate), 0, _count - 1);
        }

        int lo = 0;
        int hi = _count - 1;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo + 1) >> 1);
            if (Offset(mid) <= y)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo;
    }

    /// <summary>Records a measured height; returns how much the row's height changed (0 when it did not).</summary>
    public double Measure(int index, double height)
    {
        if (!_variable || (uint)index >= (uint)_count || !double.IsFinite(height) || height < 0)
        {
            return 0;
        }

        double d = height - _estimate;
        double before = _measured[index] ? _delta[index] : 0;
        _measured[index] = true;
        if (d == before)
        {
            return 0;
        }

        _delta[index] = d;
        for (int i = index + 1; i <= _count; i += i & -i)
        {
            _tree[i] += d - before;
        }

        return d - before;
    }

    public void Insert(int index, int count)
    {
        if (!_variable)
        {
            _count += count;
            return;
        }

        var delta = new double[_count + count];
        var measured = new bool[_count + count];
        Array.Copy(_delta, 0, delta, 0, index);
        Array.Copy(_measured, 0, measured, 0, index);
        Array.Copy(_delta, index, delta, index + count, _count - index);
        Array.Copy(_measured, index, measured, index + count, _count - index);
        _count += count;
        _delta = delta;
        _measured = measured;
        Rebuild();
    }

    public void Remove(int index, int count)
    {
        if (!_variable)
        {
            _count -= count;
            return;
        }

        var delta = new double[_count - count];
        var measured = new bool[_count - count];
        Array.Copy(_delta, 0, delta, 0, index);
        Array.Copy(_measured, 0, measured, 0, index);
        Array.Copy(_delta, index + count, delta, index, _count - index - count);
        Array.Copy(_measured, index + count, measured, index, _count - index - count);
        _count -= count;
        _delta = delta;
        _measured = measured;
        Rebuild();
    }

    /// <summary>Forgets the measurement of rows <paramref name="index"/> to <paramref name="index"/> + <paramref name="count"/> - 1, so they are measured again.</summary>
    public void Forget(int index, int count)
    {
        if (!_variable)
        {
            return;
        }

        int end = Math.Min(_count, index + count);
        for (int i = Math.Max(0, index); i < end; i++)
        {
            if (_measured[i])
            {
                Measure(i, _estimate);
                _measured[i] = false;
            }
        }
    }

    private void Rebuild()
    {
        _tree = new double[_count + 1];
        for (int i = 1; i <= _count; i++)
        {
            _tree[i] += _delta[i - 1];
            int parent = i + (i & -i);
            if (parent <= _count)
            {
                _tree[parent] += _tree[i];
            }
        }
    }
}
