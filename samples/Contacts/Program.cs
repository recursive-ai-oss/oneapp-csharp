using Contacts;
using OneApp;
using OnePlatform;

// Contacts: a hundred thousand people in a virtual list and a data table.
//
//   Contacts                       open the window
//   Contacts --rows 20000          how many people (100000 by default)
//   Contacts --mode table          start on list, table, variable (rows of different heights) or plain (every row built, for comparison)
//   Contacts --cpu                 draw with the CPU rasterizer instead of the GPU
//   Contacts --headless            no window or GPU; drive it through the development listener
/// <summary>The entry point is a method, not top-level statements, so the phone hosts can call it.</summary>
internal static class Program
{
    internal static int Main(string[] args)
    {
        bool headless = args.Contains("--headless");
        int rows = int.TryParse(ArgValue(args, "--rows"), out int n) && n >= 0 ? n : 100_000;
        var app = new ContactsApp(rows) { Mode = ArgValue(args, "--mode") ?? "list", Dark = args.Contains("--dark") };
        using var host = AppHost.Create(new AppOptions(app)
        {
            Title = "Contacts",
            AppId = "dev.oneapp.contacts",
            Width = 900,
            Height = 640,
            Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
            UseGpu = !headless && !args.Contains("--cpu"),
        });
        host.Run();
        return 0;
    }

    private static string? ArgValue(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
