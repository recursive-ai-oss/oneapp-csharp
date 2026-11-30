using OneUI.Components;

namespace TodoSample;

/// <summary>One row of the list; the parent passes the data and the two callbacks.</summary>
public partial class TodoRow
{
    [Param]
    public partial string Title { get; set; }

    [Param]
    public partial bool Done { get; set; }

    [Param]
    public partial Action? OnToggle { get; set; }

    [Param]
    public partial Action? OnRemove { get; set; }

    public TodoRow() => Title = "";
}
