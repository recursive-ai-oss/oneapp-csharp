using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One button of a <see cref="ToggleGroup"/>. Pressing it flips its <see cref="Value"/> in the model's pressed items.</summary>
/// <remarks>
/// It is a button with <c>aria-pressed</c>. Items must be present from the start and in display order. Attributes the page writes on the tag that are not
/// parameters (<c>aria-label</c>, <c>class</c>, <c>data-*</c>) go to the button. All members are for the UI thread.
/// </remarks>
public partial class ToggleGroupItem
{
    private ElementRef Button { get; } = new();

    private Action? _modelChanged;
    private ToggleGroupModel? _subscribed;

    /// <summary>The shared state. Required.</summary>
    [Param(Required = true)]
    public partial ToggleGroupModel Model { get; set; }

    /// <summary>The value that names this item in <see cref="ToggleGroupModel.Values"/>. Required.</summary>
    [Param(Required = true)]
    public partial string Value { get; set; }

    /// <summary>Whether the item is dimmed, cannot be pressed and is skipped by the arrow keys.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether this item is on.</summary>
    public bool On => Model.IsOn(Value);

    private bool TabStop => Model.IsTabStop(this);

    private bool IsOutline => Model.Variant == ToggleVariant.Outline;

    private bool IsSm => Model.Size == ToggleSize.Sm;

    private bool IsLg => Model.Size == ToggleSize.Lg;

    private bool IsJoined => Model.Spacing == 0;

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates an item with a placeholder model; the parent's arguments replace it before the first build.</summary>
    public ToggleGroupItem()
    {
        Model = new ToggleGroupModel();
        Value = "";
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
        _subscribed.Register(this);
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Unregister(this);
            _subscribed.Changed -= _modelChanged;
        }
    }

    internal void FocusButton() => Button.Focus();

    private void Press()
    {
        if (!Disabled)
        {
            Model.SetTabStop(this);
            Model.Toggle(Value);
        }
    }

    private void Focused() => Model.SetTabStop(this);

    private void Key(KeyboardEvent e)
    {
        if (Model.Navigate(this, e.Key))
        {
            e.PreventDefault();
        }
    }
}
