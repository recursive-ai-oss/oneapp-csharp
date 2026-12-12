using OneApp;
using OneApp.Kit.Gallery;
using OnePlatform;

// Every language the kit's CodeBlock colours, and a block that grows a line at a time.
//
//   CodeColours              open the window
//   CodeColours --dark       the dark theme
//   CodeColours --lines N    start the growing block with N lines
//   CodeColours --headless   no window or GPU; drive it through the development listener
internal static class Program
{
    internal static int Main(string[] args)
    {
        bool headless = args.Contains("--headless");
        int at = Array.IndexOf(args, "--lines");
        var page = new CodeGallery { Dark = args.Contains("--dark") };
        if (at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out int lines) && lines > 0)
        {
            page.Streamed = CodeGallery.Lines(lines);
        }

        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "Code colours",
            AppId = "dev.oneapp.codecolours",
            Width = 1240,
            Height = 1900,
            Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
            UseGpu = !headless,
        });
        host.Run();
        return 0;
    }
}
