using OneApp;
using OnePlatform;
using Relay;

// Relay: a deployment console built from OneUI components and the kit.
//
//   Relay                          open the window and run until it is closed
//   Relay --dark                   start with the dark tokens
//   Relay --screen deployments     start on overview, deployments, services or settings
//   Relay --headless               no window or GPU; drive it through the development listener
//   Relay --size 390x780           the first window size (a phone-sized window shows the compact layout)
/// <summary>The entry point is a method, not top-level statements, so the phone hosts can call it.</summary>
internal static class Program
{
    internal static int Main(string[] args)
    {
        bool headless = args.Contains("--headless");
        (int width, int height) = (1200, 720);
        if (ArgValue(args, "--size") is { } size && size.Split('x') is [var w, var h] && int.TryParse(w, out int pw) && int.TryParse(h, out int ph))
        {
            (width, height) = (pw, ph);
        }

        // The dark tokens are the app's own state: they start from the system's colour scheme unless --dark says otherwise, and follow it while the app runs.
        var relay = new RelayApp { Dark = args.Contains("--dark"), Screen = ArgValue(args, "--screen") ?? "overview" };
        using var host = AppHost.Create(new AppOptions(relay)
        {
            Title = "Relay",
            AppId = "dev.oneapp.relay",
            Width = width,
            Height = height,
            Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
            UseGpu = !headless,
        });

        if (!args.Contains("--dark"))
        {
            relay.Dark = host.SystemAppearance.ColorScheme == ColorScheme.Dark;
            host.AppearanceChanged += a => relay.Dark = a.ColorScheme == ColorScheme.Dark;
        }

        host.Run();
        return 0;
    }

    private static string? ArgValue(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
