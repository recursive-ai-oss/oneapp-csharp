using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class FieldsHost
{
    [State]
    public partial string Name { get; set; }

    [State]
    public partial string Notes { get; set; }

    [State]
    public partial bool Bad { get; set; }

    [State]
    public partial bool Locked { get; set; }

    [State]
    public partial string? Src { get; set; }

    public FieldsHost()
    {
        Name = "";
        Notes = "";
        Src = "data:image/png;base64,AAAA";
    }
}
