using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The window of a <see cref="Carousel"/> that clips the slides and slides them past.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class CarouselContent
{
    private Action? _modelChanged;
    private CarouselModel? _subscribed;

    /// <summary>The shared position. Required.</summary>
    [Param(Required = true)]
    public partial CarouselModel Model { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates the content with a placeholder model.</summary>
    public CarouselContent() => Model = new CarouselModel();

    private bool Vertical => Model.Orientation == Orientation.Vertical;

    // Each slide is as wide as the track divided by the slides in view, so one step is one slide's share of the track.
    private string Shift
    {
        get
        {
            string amount = (-Model.Index * 100.0 / Math.Max(1, Model.SlidesToShow)).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
            return Vertical ? "translateY(" + amount + "%)" : "translateX(" + amount + "%)";
        }
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;

        // Slides mounted before this part changed the model before it listened.
        Revision++;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
        }
    }
}
