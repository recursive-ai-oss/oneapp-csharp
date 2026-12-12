using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The button that shows or hides a <see cref="CollapsibleContent"/>. It has no look of its own beyond a focus ring: its content (text, an icon,
/// or a <see cref="Button"/>-like look from the page's <c>class</c>) is the label.
/// </summary>
/// <remarks>It carries <c>aria-expanded</c> and <c>aria-controls</c>; give it an accessible name when its content is only an icon. All members are for the UI thread.</remarks>
public partial class CollapsibleTrigger
{
    private Action? _modelChanged;
    private CollapsibleModel? _subscribed;

    /// <summary>The shared open state. Required.</summary>
    [Param(Required = true)]
    public partial CollapsibleModel Model { get; set; }

    [State]
    private partial int Revision { get; set; }

    private bool Expanded => Model.Open;

    private bool IsDisabled => Model.Disabled;

    /// <summary>Creates a trigger with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public CollapsibleTrigger() => Model = new CollapsibleModel();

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

    private void Toggle()
    {
        if (!Model.Disabled)
        {
            Model.Open = !Model.Open;
        }
    }
}
