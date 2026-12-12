using OneApp;
using OneApp.Kit.Gallery;
using OnePlatform;

// The kit's radio groups, sliders, progress bars, alerts, skeletons, spinners, accordions, collapsibles, breadcrumbs, pagination and toggles.
//
//   KitControls              open the window
//   KitControls --dark       the dark theme
//   KitControls --headless   no window or GPU; drive it through the development listener
internal static class Program
{
    internal static int Main(string[] args)
    {
        bool headless = args.Contains("--headless");
        using var host = AppHost.Create(new AppOptions(new ControlsGallery { Dark = args.Contains("--dark") })
        {
            Title = "Kit controls",
            AppId = "dev.oneapp.kitcontrols",
            Width = 980,
            Height = 1200,
            Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
            UseGpu = !headless,
        });
        host.Run();
        return 0;
    }
}
