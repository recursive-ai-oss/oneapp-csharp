namespace OneApp.Kit;

/// <summary>
/// A list of steps an agent takes: tool calls, reasoning, sources, plan items. Each step is a <see cref="TraceLine"/>, or a <see cref="TraceCollapsible"/> that expands to its detail.
/// All lines share one shape, so a reasoning summary and a tool call read alike.
/// </summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class Trace
{
}
