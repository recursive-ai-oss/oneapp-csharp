using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A row (or column) of slides shown one or several at a time, moved with <see cref="CarouselPrevious"/> and <see cref="CarouselNext"/> or the arrow keys.
/// Inside it go a <see cref="CarouselContent"/> holding <see cref="CarouselItem"/>s, and the two buttons.
/// </summary>
/// <remarks>
/// It follows the WAI-ARIA carousel pattern: the root is <c>role="region"</c> with <c>aria-roledescription="carousel"</c>, each slide is a group with
/// <c>aria-roledescription="slide"</c> labelled "n of N", and the arrow keys along the axis move it. All members are for the UI thread.
/// </remarks>
public partial class Carousel
{
    private Action? _modelChanged;
    private CarouselModel? _subscribed;

    /// <summary>The shared position. Required.</summary>
    [Param(Required = true)]
    public partial CarouselModel Model { get; set; }

    /// <summary>The direction slides move in. Default horizontal.</summary>
    [Param]
    public partial Orientation Orientation { get; set; }

    /// <summary>Whether going past the last slide wraps to the first. Default false.</summary>
    [Param]
    public partial bool Loop { get; set; }

    /// <summary>How many slides are in view at once. Default 1.</summary>
    [Param]
    public partial int SlidesToShow { get; set; }

    /// <summary>The accessible name of the carousel; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a horizontal carousel showing one slide, with a placeholder model.</summary>
    public Carousel()
    {
        Model = new CarouselModel();
        SlidesToShow = 1;
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _subscribed.Configure(Orientation, Loop, SlidesToShow);
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
        }
    }

    private void Key(KeyboardEvent e)
    {
        bool vertical = Orientation == Orientation.Vertical;
        switch (e.Key)
        {
            case "ArrowLeft" when !vertical:
            case "ArrowUp" when vertical:
                e.PreventDefault();
                Model.Previous();
                break;
            case "ArrowRight" when !vertical:
            case "ArrowDown" when vertical:
                e.PreventDefault();
                Model.Next();
                break;
        }
    }
}
