using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The part of a <see cref="Collapsible"/> that is shown while it is open. It is in the document only while open.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class CollapsibleContent
{
    private Action? _modelChanged;
    private CollapsibleModel? _subscribed;

    /// <summary>The shared open state. Required.</summary>
    [Param(Required = true)]
    public partial CollapsibleModel Model { get; set; }

    [State]
    private partial int Revision { get; set; }

    private bool Shown => Model.Open;

    /// <summary>Creates the content with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public CollapsibleContent() => Model = new CollapsibleModel();

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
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
}
