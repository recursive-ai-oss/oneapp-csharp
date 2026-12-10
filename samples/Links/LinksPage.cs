using OneApp;
using OneUI.Components;

namespace LinksApp;

/// <summary>A page of links, fragment targets, access keys and an app-wide Ctrl+K shortcut.</summary>
public partial class LinksPage
{
    [State]
    public partial string Last { get; set; }

    [State]
    public partial int Saves { get; set; }

    [State]
    public partial bool PaletteOpen { get; set; }

    public LinksPage() => Last = "none";

    private void Save() => Saves++;

    /// <summary>Takes app-wide keys: with nothing focused they arrive here, as on the page's root.</summary>
    public void TogglePalette() => PaletteOpen = !PaletteOpen;

    /// <summary>Takes the app's own routes: an in-app link the page names with a relative address.</summary>
    public void Route(LinkActivation link) => Last = link.Href;
}
