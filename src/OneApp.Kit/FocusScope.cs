using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// Placed inside an overlay's open content: it tells the overlay when the content appears and goes away, which is when focus moves in
/// and returns to the trigger. It draws nothing.
/// </summary>
/// <remarks>Internal to the kit. All members are for the UI thread.</remarks>
internal partial class FocusScope
{
    /// <summary>Called after the content is on screen.</summary>
    [Param]
    public partial Action? OnEnter { get; set; }

    /// <summary>Called when the content is about to go away.</summary>
    [Param]
    public partial Action? OnExit { get; set; }

    protected override void OnMounted() => OnEnter?.Invoke();

    protected override void OnDisposed() => OnExit?.Invoke();
}
