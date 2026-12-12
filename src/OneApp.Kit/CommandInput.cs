using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The search field of a <see cref="Command"/>, with a magnifier. Typing filters the items; the arrow keys, Home, End and Enter drive the list without leaving the field. All members are for the UI thread.</summary>
public partial class CommandInput
{
    private Action? _changed;
    private CommandModel? _subscribed;

    /// <summary>The shared palette state. Required.</summary>
    [Param(Required = true)]
    public partial CommandModel Model { get; set; }

    /// <summary>The hint shown while the field is empty.</summary>
    [Param]
    public partial string? Placeholder { get; set; }

    /// <summary>The field's accessible name. Default "Search".</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    /// <summary>The field's element id; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    [State]
    private partial int Revision { get; set; }

    private ElementRef Field { get; } = new();

    private string? ActiveId => Revision >= 0 ? Model.Selected?.ElementId : null;

    /// <summary>Creates a field with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public CommandInput()
    {
        Model = new CommandModel();
        AriaLabel = "Search";
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _changed = () => Revision++;
        _subscribed.Changed += _changed;
        Revision++;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _changed;
        }
    }

    private string SearchText
    {
        get => Revision >= 0 ? Model.Search : "";
        set => Model.Search = value;
    }

    private void Keys(KeyboardEvent e)
    {
        switch (e.Key)
        {
            case "ArrowDown":
                e.PreventDefault();
                Model.Move(1);
                break;
            case "ArrowUp":
                e.PreventDefault();
                Model.Move(-1);
                break;
            case "Home" when (e.Modifiers & EventModifiers.Control) != 0:
                e.PreventDefault();
                Model.MoveTo(first: true);
                break;
            case "End" when (e.Modifiers & EventModifiers.Control) != 0:
                e.PreventDefault();
                Model.MoveTo(first: false);
                break;
            case "Enter":
                e.PreventDefault();
                Model.Activate();
                break;
        }
    }
}
