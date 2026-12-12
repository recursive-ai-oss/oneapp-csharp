using OneUI.Components;

namespace AccessibleApp;

/// <summary>Headings, landmarks and form controls named each way HTML names them, with a button that says it was pressed.</summary>
public partial class AccessiblePage
{
    [State]
    public partial string Status { get; set; }

    public AccessiblePage() => Status = "Not saved";

    private void Save() => Status = "Saved";
}
