namespace OneApp.Kit;

/// <summary>
/// The shared state of a <see cref="PaginationBar"/>: the current page and how many pages there are. The app creates one, passes it as <c>Model</c>,
/// and may read or set <see cref="Page"/> at any time.
/// </summary>
/// <remarks>Pages are numbered from 1. Not thread-safe; use it on the UI thread like the components that show it.</remarks>
public sealed class PaginationModel
{
    private int _page;
    private int _pageCount;
    private int _siblings = 1;

    /// <summary>Creates a model.</summary>
    /// <param name="pageCount">How many pages there are; below 1 is treated as 1.</param>
    /// <param name="page">The page that starts current, clamped to the range.</param>
    public PaginationModel(int pageCount, int page = 1)
    {
        _pageCount = Math.Max(1, pageCount);
        _page = Math.Clamp(page, 1, _pageCount);
    }

    /// <summary>The current page, from 1 to <see cref="PageCount"/>. Setting it clamps to the range and raises <see cref="Changed"/> and <see cref="PageChanged"/> if it differs.</summary>
    public int Page
    {
        get => _page;
        set
        {
            int v = Math.Clamp(value, 1, _pageCount);
            if (v != _page)
            {
                _page = v;
                Changed?.Invoke();
                PageChanged?.Invoke(v);
            }
        }
    }

    /// <summary>How many pages there are, at least 1. Setting it keeps <see cref="Page"/> in range and raises <see cref="Changed"/> if anything differs.</summary>
    public int PageCount
    {
        get => _pageCount;
        set
        {
            int v = Math.Max(1, value);
            if (v != _pageCount)
            {
                _pageCount = v;
                int clamped = Math.Min(_page, v);
                bool moved = clamped != _page;
                _page = clamped;
                Changed?.Invoke();
                if (moved)
                {
                    PageChanged?.Invoke(clamped);
                }
            }
        }
    }

    /// <summary>How many page numbers show on each side of the current page before a gap becomes an ellipsis. Default 1.</summary>
    public int Siblings
    {
        get => _siblings;
        set
        {
            int v = Math.Max(0, value);
            if (v != _siblings)
            {
                _siblings = v;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>Whether there is a page before the current one.</summary>
    public bool CanPrevious => _page > 1;

    /// <summary>Whether there is a page after the current one.</summary>
    public bool CanNext => _page < _pageCount;

    /// <summary>Raised after <see cref="Page"/>, <see cref="PageCount"/> or <see cref="Siblings"/> changes, for the components that show them.</summary>
    public event Action? Changed;

    /// <summary>Raised with the new page after <see cref="Page"/> changes, for the app.</summary>
    public event Action<int>? PageChanged;

    /// <summary>Goes to the previous page if there is one.</summary>
    public void Previous() => Page = _page - 1;

    /// <summary>Goes to the next page if there is one.</summary>
    public void Next() => Page = _page + 1;

    /// <summary>
    /// The entries a pager shows: always the first and last page and the current page with <see cref="Siblings"/> on each side, with a 0 for an ellipsis
    /// where pages are left out. The number of entries stays the same wherever the current page is, so a bar does not change width as the person pages
    /// (near an end it shows more pages on that side). A model with few pages lists them all.
    /// </summary>
    /// <returns>Page numbers, with 0 for an ellipsis.</returns>
    public IReadOnlyList<int> Items()
    {
        var result = new List<int>();
        int n = _pageCount;
        int s = _siblings;
        if (n <= (2 * s) + 5)
        {
            for (int p = 1; p <= n; p++)
            {
                result.Add(p);
            }

            return result;
        }

        int low = Math.Max(_page - s, 1);
        int high = Math.Min(_page + s, n);
        bool gapLeft = low > 3;
        bool gapRight = high < n - 2;
        int run = 3 + (2 * s);
        if (!gapLeft)
        {
            for (int p = 1; p <= run; p++)
            {
                result.Add(p);
            }

            result.Add(0);
            result.Add(n);
        }
        else if (!gapRight)
        {
            result.Add(1);
            result.Add(0);
            for (int p = n - run + 1; p <= n; p++)
            {
                result.Add(p);
            }
        }
        else
        {
            result.Add(1);
            result.Add(0);
            for (int p = low; p <= high; p++)
            {
                result.Add(p);
            }

            result.Add(0);
            result.Add(n);
        }

        return result;
    }
}
