using OneApp.Kit;
using OneUI.Components;

namespace MyApp;

/// <summary>The window's page: a greeting card with a name field and a counter button.</summary>
public partial class MainPage
{
    [State]
    private partial string Name { get; set; }

    [State]
    private partial int Clicks { get; set; }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        Name = "World";
    }
}
