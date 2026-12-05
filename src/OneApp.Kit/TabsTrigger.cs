using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// One tab button inside a <see cref="TabsList"/>. Clicking it selects its <see cref="Value"/>. Only the selected trigger is in the Tab
/// order (<c>tabindex="0"</c>); the others have <c>tabindex="-1"</c> and are reached with the arrow keys, as the WAI-ARIA tabs pattern asks.
/// </summary>
/// <remarks>Triggers must be present from the start and in display order; this kit does not support adding or reordering them at run time. All members are for the UI thread.</remarks>
public partial class TabsTrigger
{
    private ElementRef Button { get; } = new();

    private Action? _modelChanged;
    private TabsModel? _subscribed;

    /// <summary>The shared selection. Required.</summary>
    [Param(Required = true)]
    public partial TabsModel Model { get; set; }

    /// <summary>The value this tab selects; it pairs the trigger with the <see cref="TabsContent"/> that has the same value. Required.</summary>
    [Param(Required = true)]
    public partial string Value { get; set; }

    /// <summary>Whether the tab is dimmed, cannot be chosen and is skipped by the arrow keys.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether the list around this trigger uses the line look; set it to match <see cref="TabsList.Variant"/>.</summary>
    [Param]
    public partial bool Line { get; set; }

    /// <summary>Whether this tab is the selected one.</summary>
    public bool Selected => Model.Value == Value;

    /// <summary>Counts model changes. It is state only so that a change of the shared selection makes the component re-read <see cref="Selected"/>.</summary>
    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a trigger with a placeholder model; the parent's arguments replace it before the first build.</summary>
    public TabsTrigger()
    {
        Model = new TabsModel("");
        Value = "";
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _subscribed.Register(this);
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
            _subscribed.Unregister(this);
        }
    }

    internal void FocusButton() => Button.Focus();

    private void Choose()
    {
        if (!Disabled)
        {
            Model.Value = Value;
        }
    }
}
