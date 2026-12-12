using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A <see cref="Command"/> palette in a modal window high on the page, for opening with a hotkey. The default slot holds the palette's parts
/// (<see cref="CommandInput"/>, <see cref="CommandList"/> and so on, sharing <see cref="Model"/>); the <c>trigger</c> slot may hold an element that opens it.
/// </summary>
/// <remarks>
/// A modal dialog like <see cref="Dialog"/>: focus moves into the search field when it opens, Tab stays inside, Escape and a click on the backdrop close it and focus
/// returns to where it was. It does not bind a hotkey; set <see cref="Open"/> from your own key handler (for example Ctrl+K). The component keeps its own open state; a parent that
/// owns it passes <see cref="Open"/> and <see cref="OnOpenChange"/>. All members are for the UI thread.
/// </remarks>
public partial class CommandDialog
{
    /// <summary>Whether the palette is showing.</summary>
    [Param]
    public partial bool Open { get; set; }

    /// <summary>Called with <c>false</c> after the person closes the palette and with <c>true</c> after the trigger opens it.</summary>
    [Param]
    public partial Action<bool>? OnOpenChange { get; set; }

    /// <summary>The shared palette state. Required.</summary>
    [Param(Required = true)]
    public partial CommandModel Model { get; set; }

    /// <summary>The window's accessible name. Default "Command palette".</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    /// <summary>The widest the window gets, as a CSS length. Default <c>32rem</c>.</summary>
    [Param]
    public partial string MaxWidth { get; set; }

    /// <summary>Creates a closed palette window with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public CommandDialog()
    {
        Model = new CommandModel();
        AriaLabel = "Command palette";
        MaxWidth = "32rem";
    }

    // A palette starts empty each time it opens, however it was closed (an item's handler may close it without going through the dialog).
    private void Opened() => Model.Search = "";

    private void Changed(bool open)
    {
        Open = open;
        OnOpenChange?.Invoke(open);
    }
}
