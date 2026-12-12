using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>The kit's sheet, drawer, hover card, context menu, menubar, navigation menu, command palette and combobox; when <see cref="Show"/> names one it starts open.</summary>
public partial class GroupBGallery
{
    /// <summary>The demo to show, already open: <c>sheet</c>, <c>drawer</c>, <c>hover-card</c>, <c>context-menu</c>, <c>menubar</c>, <c>navigation-menu</c>, <c>command</c>, <c>command-dialog</c> or <c>combobox</c>. Null shows every demo closed.</summary>
    [Param]
    public partial string? Show { get; set; }

    [State]
    private partial bool SheetOpen { get; set; }

    [State]
    private partial bool DrawerOpen { get; set; }

    [State]
    private partial bool HoverOpen { get; set; }

    [State]
    private partial bool PaletteOpen { get; set; }

    [State]
    private partial bool ComboOpen { get; set; }

    [State]
    private partial string? Framework { get; set; }

    [State]
    private partial string LastAction { get; set; }

    [State]
    private partial bool Bookmarks { get; set; }

    [State]
    private partial bool FullUrls { get; set; }

    [State]
    private partial string Person { get; set; }

    [State]
    private partial int ModelRevision { get; set; }

    /// <summary>The context menu's state.</summary>
    public MenuModel Surface { get; } = new();

    /// <summary>The menubar's state.</summary>
    public MenubarModel Bar { get; } = new();

    /// <summary>The File menu's state.</summary>
    public MenuModel FileMenu { get; } = new();

    /// <summary>The Edit menu's state.</summary>
    public MenuModel EditMenu { get; } = new();

    /// <summary>The View menu's state.</summary>
    public MenuModel ViewMenu { get; } = new();

    /// <summary>The navigation menu's state.</summary>
    public NavigationMenuModel Nav { get; } = new();

    /// <summary>The inline command palette's state.</summary>
    public CommandModel Palette { get; } = new();

    /// <summary>The command window's state.</summary>
    public CommandModel Spotlight { get; } = new();

    /// <summary>The frameworks the combobox offers.</summary>
    public IReadOnlyList<ComboboxOption> Frameworks { get; } =
    [
        new("next.js", "Next.js"),
        new("sveltekit", "SvelteKit"),
        new("nuxt.js", "Nuxt.js"),
        new("remix", "Remix"),
        new("astro", "Astro"),
    ];

    /// <summary>Creates the gallery.</summary>
    public GroupBGallery()
    {
        LastAction = "";
        Person = "pedro";
        Surface.Changed += () => ModelRevision++;
        FileMenu.Changed += () => ModelRevision++;
    }

    private bool Shows(string demo) => Show is null || Show == demo;

    /// <inheritdoc />
    protected override void OnMounted()
    {
        SheetOpen = Show == "sheet";
        DrawerOpen = Show == "drawer";
        HoverOpen = Show == "hover-card";
        PaletteOpen = Show == "command-dialog";
        ComboOpen = Show == "combobox";
        FileMenu.Open = Show == "menubar";
        Bookmarks = true;
        if (Show == "context-menu")
        {
            Surface.OpenAt(380, 150);
        }

        if (Show == "navigation-menu")
        {
            Nav.Value = "Getting started";
        }
    }
}
