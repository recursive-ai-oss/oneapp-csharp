using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A small heading above a group of options in a <see cref="SelectBox"/>. Give it the select's model so the list can line the chosen option up with the trigger.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class SelectLabel
{
    private SelectModel? _registered;

    /// <summary>The shared select state. Required.</summary>
    [Param(Required = true)]
    public partial SelectModel Model { get; set; }

    /// <summary>Creates a label with a placeholder model; the parent's argument replaces it before the first build.</summary>
    public SelectLabel() => Model = new SelectModel();

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _registered = Model;
        _registered.AddFiller(this, SelectModel.LabelHeight);
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _registered?.Remove(this);
}
