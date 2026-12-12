using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A region that can be expanded and collapsed: a <see cref="CollapsibleTrigger"/> that shows or hides a <see cref="CollapsibleContent"/>, sharing a
/// <see cref="CollapsibleModel"/>. This root only groups them.
/// </summary>
/// <remarks>Follows the WAI-ARIA disclosure pattern. Attributes the page writes on the tag that are not parameters go to the root element. All members are for the UI thread.</remarks>
public partial class Collapsible
{
    private Action? _modelChanged;
    private CollapsibleModel? _subscribed;

    /// <summary>The shared open state. Required.</summary>
    [Param(Required = true)]
    public partial CollapsibleModel Model { get; set; }

    [State]
    private partial int Revision { get; set; }

    private string StateName => Model.Open ? "open" : "closed";

    /// <summary>Creates the root with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public Collapsible() => Model = new CollapsibleModel();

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
