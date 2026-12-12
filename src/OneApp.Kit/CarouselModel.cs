namespace OneApp.Kit;

/// <summary>
/// The shared state of one <see cref="Carousel"/>: which slide is first in view and how many slides there are. The app creates one and passes it as
/// <c>Model</c> to the <see cref="Carousel"/>, its <see cref="CarouselContent"/>, every <see cref="CarouselItem"/>, <see cref="CarouselPrevious"/> and
/// <see cref="CarouselNext"/>; it may move the carousel itself with <see cref="Index"/>, <see cref="Next"/> and <see cref="Previous"/>.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class CarouselModel
{
    private int _index;
    private int _count;

    /// <summary>Raised after the slide in view or the number of slides changes.</summary>
    public event Action? Changed;

    /// <summary>The direction slides move in; set by <see cref="Carousel"/>.</summary>
    public Orientation Orientation { get; set; }

    /// <summary>Whether Next after the last slide wraps to the first; set by <see cref="Carousel"/>.</summary>
    public bool Loop { get; set; }

    /// <summary>How many slides are in view at once (at least 1); set by <see cref="Carousel"/>.</summary>
    public int SlidesToShow { get; set; } = 1;

    /// <summary>The number of slides.</summary>
    public int Count => _count;

    /// <summary>The first slide in view, from 0. Setting it clamps to the slides that leave the view full and raises <see cref="Changed"/> if it moved.</summary>
    public int Index
    {
        get => _index;
        set
        {
            int next = Math.Clamp(value, 0, LastIndex);
            if (next != _index)
            {
                _index = next;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>The largest <see cref="Index"/>: the first slide of the last full view.</summary>
    public int LastIndex => Math.Max(0, _count - Math.Max(1, SlidesToShow));

    /// <summary>Whether <see cref="Previous"/> would move.</summary>
    public bool CanPrevious => Loop ? _count > Math.Max(1, SlidesToShow) : _index > 0;

    /// <summary>Whether <see cref="Next"/> would move.</summary>
    public bool CanNext => Loop ? _count > Math.Max(1, SlidesToShow) : _index < LastIndex;

    /// <summary>Moves one slide back, wrapping when <see cref="Loop"/> is set.</summary>
    public void Previous()
    {
        if (CanPrevious)
        {
            Index = _index == 0 ? LastIndex : _index - 1;
        }
    }

    /// <summary>Moves one slide forward, wrapping when <see cref="Loop"/> is set.</summary>
    public void Next()
    {
        if (CanNext)
        {
            Index = _index >= LastIndex ? 0 : _index + 1;
        }
    }

    internal int AddItem()
    {
        _count++;
        Changed?.Invoke();
        return _count - 1;
    }

    internal void RemoveItem()
    {
        _count = Math.Max(0, _count - 1);
        _index = Math.Clamp(_index, 0, LastIndex);
        Changed?.Invoke();
    }

    internal void Configure(Orientation orientation, bool loop, int slidesToShow)
    {
        Orientation = orientation;
        Loop = loop;
        SlidesToShow = Math.Max(1, slidesToShow);
    }
}
