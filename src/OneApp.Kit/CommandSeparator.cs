using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A rule between groups of a <see cref="Command"/>. It hides while a search is typed, when groups come and go. All members are for the UI thread.</summary>
public partial class CommandSeparator
{
    private Action? _changed;
    private CommandModel? _subscribed;

    /// <summary>The shared palette state. Required.</summary>
    [Param(Required = true)]
    public partial CommandModel Model { get; set; }

    [State]
    private partial int Revision { get; set; }

    private bool Shown => Revision < 0 || !Model.Searching;

    /// <summary>Creates a separator with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public CommandSeparator() => Model = new CommandModel();

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _changed = () => Revision++;
        _subscribed.Changed += _changed;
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
