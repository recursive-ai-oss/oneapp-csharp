using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The title of a <see cref="Sheet"/> or <see cref="Drawer"/>; it names the panel when <see cref="SheetId"/> matches the panel's <c>Id</c>. All members are for the UI thread.</summary>
public partial class SheetTitle
{
    /// <summary>The <c>Id</c> of the sheet or drawer this titles; null for none.</summary>
    [Param]
    public partial string? SheetId { get; set; }

    private string? PartId => SheetId is null ? null : SheetId + "-title";
}
