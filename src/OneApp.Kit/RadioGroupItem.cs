using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One radio button of a <see cref="RadioGroup"/>. Choosing it sets the model's <see cref="RadioGroupModel.Value"/> to its <see cref="Value"/>.</summary>
/// <remarks>
/// It is a <c>role="radio"</c> button with <c>aria-checked</c>. Radios must be present from the start and in display order. Put the visible label in a
/// <see cref="Label"/> whose <c>For</c> is this radio's <see cref="Id"/>. All members are for the UI thread.
/// </remarks>
public partial class RadioGroupItem
{
    private ElementRef Button { get; } = new();

    private Action? _modelChanged;
    private RadioGroupModel? _subscribed;

    /// <summary>The shared choice. Required.</summary>
    [Param(Required = true)]
    public partial RadioGroupModel Model { get; set; }

    /// <summary>The value this radio chooses. Required.</summary>
    [Param(Required = true)]
    public partial string Value { get; set; }

    /// <summary>Whether this radio is dimmed, cannot be chosen and is skipped by the arrow keys.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether the radio is drawn as invalid.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>The element id, so a <see cref="Label"/> can name the radio; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The accessible name for a radio without a visible label; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Whether this radio is the chosen one.</summary>
    public bool Checked => Model.Value == Value;

    private bool IsDisabled => Disabled || Model.Disabled;

    private bool TabStop => Model.IsTabStop(this);

    /// <summary>Counts model changes. It is state only so that a change of the shared choice makes the component re-read <see cref="Checked"/>.</summary>
    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a radio with a placeholder model; the parent's arguments replace it before the first build.</summary>
    public RadioGroupItem()
    {
        Model = new RadioGroupModel();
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

    private void Choose()
    {
        if (!IsDisabled)
        {
            Model.Value = Value;
        }
    }

    private void Key(KeyboardEvent e)
    {
        if (Model.Navigate(this, e.Key))
        {
            e.PreventDefault();
        }
    }
}
