namespace OneApp.Kit;

/// <summary>
/// A command palette: a search field over a list of actions that narrows as the person types. Build it from <see cref="CommandInput"/>, <see cref="CommandList"/>,
/// <see cref="CommandEmpty"/>, <see cref="CommandGroup"/>, <see cref="CommandItem"/>, <see cref="CommandSeparator"/> and <see cref="CommandShortcut"/>, all sharing one <see cref="CommandModel"/>.
/// To show it in a modal window opened with a hotkey, use <see cref="CommandDialog"/>.
/// </summary>
/// <remarks>
/// Follows the WAI-ARIA combobox pattern with a listbox popup that is always shown: focus stays in the search field (<c>role="combobox"</c>), whose
/// <c>aria-activedescendant</c> names the selected option, and the list is <c>role="listbox"</c> of <c>role="option"</c> items with <c>aria-selected</c>. Down and Up Arrow move the
/// selection (and wrap when <see cref="CommandModel.Loop"/> is set), Home and End go to the first and last, Enter runs the selected item. Typing filters; items are not reordered by relevance.
/// All members are for the UI thread.
/// </remarks>
public partial class Command
{
}
