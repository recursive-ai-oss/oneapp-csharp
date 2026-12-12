using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One slide of a <see cref="CarouselContent"/>. It is as wide as the carousel divided by <see cref="Carousel.SlidesToShow"/>, with a 16 px gutter before it.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class CarouselItem
{
    private Action? _modelChanged;
    private CarouselModel? _subscribed;
    private int _index = -1;

    /// <summary>The shared position. Required.</summary>
    [Param(Required = true)]
    public partial CarouselModel Model { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a slide with a placeholder model.</summary>
    public CarouselItem() => Model = new CarouselModel();

    private bool Vertical => Model.Orientation == Orientation.Vertical;

    private string Basis => (100.0 / Math.Max(1, Model.SlidesToShow)).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + "%";

    private string Label => (_index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " of " + Model.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
        _index = _subscribed.AddItem();
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
            _subscribed.RemoveItem();
        }
    }
}
