using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A page with one image whose address the test sets, counting the load and error events the page fires at it.</summary>
public partial class ImageStage
{
    [State]
    public partial string? Src { get; set; }

    [State]
    public partial int Loads { get; set; }

    [State]
    public partial int Errors { get; set; }

    private void Loaded() => Loads++;

    private void Failed() => Errors++;
}
