using OneApp.Kit;

namespace OneApp.Tests;

/// <summary>Kit parts whose look and behaviour are read back from the laid-out page.</summary>
public partial class KitParts
{
    public MenubarModel Bar { get; } = new();

    public MenuModel File { get; } = new();

    public CarouselModel Slides { get; } = new();

    public ResizableModel Split { get; } = new();

    public NavigationMenuModel Nav { get; } = new();
}
