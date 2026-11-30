using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One option of a <see cref="SelectBox"/>.</summary>
/// <remarks>Must sit inside a <see cref="SelectBox"/> that shares its <see cref="Model"/>. Options are in the list from the start and in display order. All members are for the UI thread.</remarks>
public partial class SelectItem
{
    private Action? _changed;
    private SelectModel? _registered;

    /// <summary>The shared select state. Required.</summary>
    [Param(Required = true)]
    public partial SelectModel Model { get; set; }

    /// <summary>The value the option stands for; it becomes <see cref="SelectModel.Value"/> when chosen. Required.</summary>
    [Param(Required = true)]
    public partial string Value { get; set; }

    /// <summary>The text shown in the list and, once chosen, in the trigger. Required.</summary>
    [Param(Required = true)]
    public partial string Text { get; set; }

    /// <summary>Whether the option is dimmed, skipped by the keys and cannot be chosen.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The option's element id, named by the trigger's <c>aria-activedescendant</c> while it is current.</summary>
    internal string OptionId { get; } = OverlayIds.Next("kit-option");

    /// <summary>Counts model changes so the option re-reads whether it is chosen or current.</summary>
    [State]
    private partial int Revision { get; set; }

    private bool Selected => Model.Value == Value;

    private bool Current => ReferenceEquals(Model.Active, this);

    /// <summary>Creates an option with a placeholder model; the parent's arguments replace it before the first build.</summary>
    public SelectItem()
    {
        Model = new SelectModel();
        Value = "";
        Text = "";
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _registered = Model;
        _registered.Add(this);
        _changed = () => Revision++;
        _registered.Changed += _changed;
        // The trigger shows the chosen option's text, which it can read only once the option is registered.
        _registered.RaiseChanged();
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_registered is not null)
        {
            _registered.Changed -= _changed;
            _registered.Remove(this);
        }
    }

    private void Hovered()
    {
        if (!Disabled)
        {
            Model.SetActive(this);
        }
    }

    private void Clicked()
    {
        if (!Disabled)
        {
            Model.Choose(this);
        }
    }
}
