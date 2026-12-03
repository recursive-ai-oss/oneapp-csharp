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
bool headless = args.Contains("--headless");
(int width, int height) = (1200, 720);
if (ArgValue("--size") is { } size && size.Split('x') is [var w, var h] && int.TryParse(w, out int pw) && int.TryParse(h, out int ph))
{
    (width, height) = (pw, ph);
}

using var host = AppHost.Create(new AppOptions(new RelayApp { Dark = args.Contains("--dark"), Screen = ArgValue("--screen") ?? "overview" })
{
    Title = "Relay",
    AppId = "dev.oneapp.relay",
    Width = width,
    Height = height,
    Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
    UseGpu = !headless,
});

host.Run();
return 0;

string? ArgValue(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
