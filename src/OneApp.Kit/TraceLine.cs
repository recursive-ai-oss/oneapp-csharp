using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// One step of a <see cref="Trace"/>: an icon, a title and an optional description. Write the title for the state: past tense when done ("Ran pnpm install"), present while
/// <see cref="TraceStatus.Running"/>, and say "Failed" in the title of an error. A line reads as plain text; to make one expand use <see cref="TraceCollapsible"/>.
/// </summary>
/// <remarks>The default slot is the description, after the title. Put your own icon in the <c>icon</c> slot. All members are for the UI thread.</remarks>
public partial class TraceLine
{
    /// <summary>The state of the step. Default <see cref="TraceStatus.Done"/>.</summary>
    [Param]
    public partial TraceStatus Status { get; set; }

    /// <summary>The step's title.</summary>
    [Param]
    public partial string Title { get; set; }

    /// <summary>Creates a line with no title.</summary>
    public TraceLine() => Title = "";

    private string StatusName => Status.ToString().ToLowerInvariant();
}
