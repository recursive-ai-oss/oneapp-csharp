using OneUI.Components;

namespace InspectionApp;

public partial class Inspection
{
    [State]
    public partial string Site { get; set; }

    [State]
    public partial string Notes { get; set; }

    [State]
    public partial bool Passed { get; set; }

    public Action? ExportRequested { get; set; }

    public Inspection()
    {
        Site = "";
        Notes = "";
    }

    private void Export() => ExportRequested?.Invoke();
}
