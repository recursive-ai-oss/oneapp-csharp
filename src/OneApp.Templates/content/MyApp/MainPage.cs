using OneApp.Kit;
using OneUI.Components;

namespace MyApp;

/// <summary>The window's page: a greeting card with a name field and a counter button; the text comes from <see cref="Greeter"/>.</summary>
public partial class MainPage
{
    /// <summary>The logic the page shows. Program.cs creates it once and passes it in.</summary>
    [Param(Required = true)]
    public partial Greeter Greeter { get; set; }

    [State]
    private partial string Name { get; set; }

    [State]
    private partial int Clicks { get; set; }

    /// <summary>Starts with the name "World". State is set here, not in OnMounted, because the page is built before OnMounted runs.</summary>
    public MainPage()
    {
        Name = "World";
    }
}
