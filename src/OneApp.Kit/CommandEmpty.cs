using OneUI.Components;

namespace OneApp.Kit;

/// <summary>What a <see cref="Command"/> shows when the search matches no item; its content is the message. It is announced politely (<c>role="status"</c>). All members are for the UI thread.</summary>
public partial class CommandEmpty
{
    private Action? _changed;
    private CommandModel? _subscribed;

    /// <summary>The shared palette state. Required.</summary>
    [Param(Required = true)]
    public partial CommandModel Model { get; set; }

    [State]
    private partial int Revision { get; set; }

    private bool Empty => Revision >= 0 && Model.Searching && !Model.HasVisible;

    /// <summary>Creates a message with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public CommandEmpty() => Model = new CommandModel();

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
