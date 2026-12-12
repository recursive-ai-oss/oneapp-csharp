using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The scrolling list of a <see cref="Command"/>: it holds the <see cref="CommandGroup"/>s, <see cref="CommandItem"/>s and <see cref="CommandSeparator"/>s and is <c>role="listbox"</c>. It is at most 300 px high. All members are for the UI thread.</summary>
public partial class CommandList
{
    /// <summary>The shared palette state. Required.</summary>
    [Param(Required = true)]
    public partial CommandModel Model { get; set; }

    /// <summary>The list's accessible name; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Creates a list with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public CommandList() => Model = new CommandModel();

    // A press on the list must not take focus from the search field.
    private static void KeepFocus(MouseEvent e) => e.PreventDefault();
}
