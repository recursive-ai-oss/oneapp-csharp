using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A <see cref="Dialog"/>'s explanatory text; it describes the dialog when <see cref="DialogId"/> matches <see cref="Dialog.Id"/>.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class DialogDescription
{
    /// <summary>The <see cref="Dialog.Id"/> of the dialog this belongs to, so the dialog can name itself by it; null for none.</summary>
    [Param]
    public partial string? DialogId { get; set; }

    private string? PartId => DialogId is null ? null : DialogId + "-description";
}
