using OneUI.Components;

namespace Relay;

/// <summary>One thing the palette can do.</summary>
/// <param name="Id">What <see cref="CommandPalette.OnRun"/> receives.</param>
/// <param name="Label">The name shown and searched.</param>
/// <param name="Hint">A short note on the right.</param>
/// <param name="Icon">An icon name from <see cref="Icons"/>.</param>
public sealed record Command(string Id, string Label, string Hint, string Icon);

/// <summary>
/// A command palette in a modal dialog: type to narrow the list, Up and Down to move, Enter to run, Escape to close. The focus stays in the field the whole time;
/// the highlighted command is the one Enter runs.
/// </summary>
public partial class CommandPalette
{
    /// <summary>The commands on offer. Required.</summary>
    [Param(Required = true)]
    public partial IReadOnlyList<Command> Commands { get; set; }

    /// <summary>Called with the id of the command to run; the palette closes itself first.</summary>
    [Param]
    public partial Action<string>? OnRun { get; set; }

    /// <summary>Called when the palette should close.</summary>
    [Param]
    public partial Action? OnClose { get; set; }

    [State]
    private partial string Query { get; set; }

    [State]
    private partial int Active { get; set; }

    /// <summary>Creates an empty palette.</summary>
    public CommandPalette()
    {
        Query = "";
    }

    // Covers the highlighted row, so scrolling it into view scrolls the row (a list row's own reference would point at the last row).
    private ElementRef Follow { get; } = new();

    private List<Command> Matches() => Commands.Where(c => c.Label.Contains(Query.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

    private string ActiveId()
    {
        var list = Matches();
        return list.Count == 0 ? "" : list[Math.Clamp(Active, 0, list.Count - 1)].Id;
    }

    private void QueryChanged(string text)
    {
        Query = text;
        Active = 0;
    }

    // Called after a keyboard move: the list scrolls just far enough to show the highlighted row, as arrowing through a native list does.
    private void KeepActiveInView()
    {
        Context.Commit();
        if (Follow.IsBound)
        {
            Follow.ScrollIntoView(ScrollAlignment.Nearest, ScrollAlignment.Nearest);
        }
    }

    private void Hover(string id) => Active = Math.Max(0, Matches().FindIndex(c => c.Id == id));

    private void DialogChanged(bool open)
    {
        if (!open)
        {
            OnClose?.Invoke();
        }
    }

    private void Run(string id)
    {
        OnClose?.Invoke();
        OnRun?.Invoke(id);
    }

    private void Keys(KeyboardEvent e)
    {
        var list = Matches();
        switch (e.Key)
        {
            case "ArrowDown" when list.Count > 0:
                e.PreventDefault();
                Active = (Math.Clamp(Active, 0, list.Count - 1) + 1) % list.Count;
                KeepActiveInView();
                break;
            case "ArrowUp" when list.Count > 0:
                e.PreventDefault();
                Active = (Math.Clamp(Active, 0, list.Count - 1) + list.Count - 1) % list.Count;
                KeepActiveInView();
                break;
            case "Enter" when list.Count > 0:
                e.PreventDefault();
                e.StopPropagation();
                Run(ActiveId());
                break;
        }
    }
}
