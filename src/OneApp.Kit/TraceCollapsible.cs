using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A <see cref="TraceLine"/> that expands to show its detail, which can hold more lines, a <see cref="CodeBlock"/> or text. The line is the disclosure button
/// (<c>aria-expanded</c>); the detail is in the document only while open and hangs under the line on a guide rule.
/// </summary>
/// <remarks>The default slot is the detail. All members are for the UI thread.</remarks>
public partial class TraceCollapsible
{
    /// <summary>The state of the step. Default <see cref="TraceStatus.Done"/>.</summary>
    [Param]
    public partial TraceStatus Status { get; set; }

    /// <summary>The step's title.</summary>
    [Param]
    public partial string Title { get; set; }

    /// <summary>Whether the detail is shown. Default false.</summary>
    [Param]
    public partial bool Open { get; set; }

    /// <summary>Called with the new state when the person opens or closes the detail.</summary>
    [Param]
    public partial Action<bool>? OnOpenChange { get; set; }

    /// <summary>Creates a closed step with no title.</summary>
    public TraceCollapsible() => Title = "";

    private void Toggle()
    {
        Open = !Open;
        OnOpenChange?.Invoke(Open);
    }
}
