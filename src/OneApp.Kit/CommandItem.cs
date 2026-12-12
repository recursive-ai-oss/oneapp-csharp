using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// One action in a <see cref="Command"/>. The default slot is what it shows (an icon, a label, a <see cref="CommandShortcut"/>); <see cref="Value"/> is the text the search matches.
/// </summary>
/// <remarks>Must sit in a <see cref="Command"/> that shares its <see cref="Model"/>. Items are registered in display order. It is a <c>role="option"</c> with <c>aria-selected</c>; the pointer moving over it selects it and a click runs it. All members are for the UI thread.</remarks>
public partial class CommandItem
{
    private Action? _changed;
    private CommandModel? _registered;

    /// <summary>The shared palette state. Required.</summary>
    [Param(Required = true)]
    public partial CommandModel Model { get; set; }

    /// <summary>The text the search matches and <see cref="CommandModel.Value"/> reports.</summary>
    [Param]
    public partial string Value { get; set; }

    /// <summary>More words the search also matches, separated by spaces; null for none.</summary>
    [Param]
    public partial string? Keywords { get; set; }

    /// <summary>The heading of the <see cref="CommandGroup"/> the item is in; null when it is in none.</summary>
    [Param]
    public partial string? Group { get; set; }

    /// <summary>Whether the item is dimmed, skipped by the keys and cannot be chosen.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Called when the item is chosen (Enter on the selection, or a click). Not called while <see cref="Disabled"/>.</summary>
    [Param]
    public partial Action<string>? OnSelect { get; set; }

    [State]
    private partial int Revision { get; set; }

    private ElementRef Element { get; } = new();

    /// <summary>The element's id; null picks a unique one. The search field's <c>aria-activedescendant</c> names it while the item is selected.</summary>
    [Param]
    public partial string? Id { get; set; }

    private readonly string _generatedId = OverlayIds.Next("kit-command-item");

    internal string ElementId => Id ?? _generatedId;

    private bool Shown => Revision < 0 || Model.IsVisible(this);

    private bool Current => Revision >= 0 && Model.IsSelected(this);

    /// <summary>Creates an item with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public CommandItem()
    {
        Model = new CommandModel();
        Value = "";
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _registered = Model;
        _changed = () =>
        {
            Revision++;
            if (Model.ScrollPending && Model.IsSelected(this) && Element.IsBound)
            {
                Element.ScrollIntoView(ScrollAlignment.Nearest);
            }
        };
        _registered.Changed += _changed;
        _registered.Register(this);
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_registered is not null)
        {
            _registered.Changed -= _changed;
            _registered.Unregister(this);
        }
    }

    private void Hovered()
    {
        if (!Disabled)
        {
            Model.Select(this, scroll: false);
        }
    }

    private void Clicked()
    {
        if (!Disabled)
        {
            Model.Select(this, scroll: false);
            Choose();
        }
    }

    internal void Choose()
    {
        if (!Disabled)
        {
            OnSelect?.Invoke(Value);
        }
    }
}
