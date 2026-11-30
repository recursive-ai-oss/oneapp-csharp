using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The panel for one tab. It exists in the document only while its tab is selected.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class TabsContent
{
    private Action? _modelChanged;
    private TabsModel? _subscribed;

    /// <summary>The shared selection. Required.</summary>
    [Param(Required = true)]
    public partial TabsModel Model { get; set; }

    /// <summary>The <see cref="TabsTrigger.Value"/> of the tab this panel belongs to. Required.</summary>
    [Param(Required = true)]
    public partial string Value { get; set; }

    /// <summary>Whether this panel's tab is the selected one.</summary>
    public bool Selected => Model.Value == Value;

    /// <summary>Counts model changes. It is state only so that a change of the shared selection makes the component re-read <see cref="Selected"/>.</summary>
    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a panel with a placeholder model; the parent's arguments replace it before the first build.</summary>
    public TabsContent()
    {
        Model = new TabsModel("");
        Value = "";
    }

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
