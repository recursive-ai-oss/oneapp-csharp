using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>A page that shows every kit component, variant and state, in the light or the dark theme.</summary>
public partial class KitGallery
{
    /// <summary>A small portrait-like picture (an SVG data URI), so the avatar has an image without a file.</summary>
    public const string Photo = "data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' width='64' height='64'><rect width='64' height='64' fill='%23c4b5fd'/><circle cx='32' cy='25' r='11' fill='%23ede9fe'/><rect x='12' y='40' width='40' height='30' rx='15' fill='%23ede9fe'/></svg>";

    /// <summary>Whether the dark tokens apply.</summary>
    [Param]
    public partial bool Dark { get; set; }

    [State]
    private partial int Clicks { get; set; }

    [State]
    private partial string Name { get; set; }

    [State]
    private partial bool Terms { get; set; }

    [State]
    private partial bool Airplane { get; set; }

    /// <summary>The selection of the default tabs.</summary>
    public TabsModel Tab { get; } = new("overview");

    /// <summary>The selection of the tabs that include a disabled trigger.</summary>
    public TabsModel DisabledTab { get; } = new("home");

    /// <summary>The selection of the line tabs.</summary>
    public TabsModel LineTab { get; } = new("overview");

    /// <summary>Creates the gallery with the light theme.</summary>
    public KitGallery() => Name = "Pedro Duarte";
}
