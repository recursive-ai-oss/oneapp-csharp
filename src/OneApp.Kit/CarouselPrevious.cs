using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The round button that moves a <see cref="Carousel"/> to its previous slide. It sits outside the slides, at the middle of the carousel's edge, and is disabled when there is no such slide.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class CarouselPrevious
{
    private Action? _modelChanged;
    private CarouselModel? _subscribed;

    /// <summary>The shared position. Required.</summary>
    [Param(Required = true)]
    public partial CarouselModel Model { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates the button with a placeholder model.</summary>
    public CarouselPrevious() => Model = new CarouselModel();

    private bool Vertical => Model.Orientation == Orientation.Vertical;

    private bool Disabled => !Model.CanPrevious;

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

    private void Clicked() => Model.Previous();
}
