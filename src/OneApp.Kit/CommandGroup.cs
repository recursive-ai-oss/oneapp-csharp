using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A labelled run of <see cref="CommandItem"/>s in a <see cref="Command"/>. <see cref="Heading"/> is its label; the items that belong to it carry the same text as their
/// <see cref="CommandItem.Group"/>, which is how the group hides itself when the search leaves none of them showing.
/// </summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class CommandGroup
{
    private Action? _changed;
    private CommandModel? _subscribed;

    /// <summary>The shared palette state. Required.</summary>
    [Param(Required = true)]
    public partial CommandModel Model { get; set; }

    /// <summary>The group's label, also the <see cref="CommandItem.Group"/> of its items.</summary>
    [Param]
    public partial string Heading { get; set; }

    [State]
    private partial int Revision { get; set; }

    private bool Shown => Revision < 0 || !Model.Searching || Model.GroupVisible(Heading);

    private string HeadingId => "kit-command-group-" + Heading.Replace(' ', '-');

    /// <summary>Creates a group with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public CommandGroup()
    {
        Model = new CommandModel();
        Heading = "";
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
}
