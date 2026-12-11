using System.Globalization;
using OneApp;
using OneApp.Settings;
using OnePlatform;
using Relay;

// Relay: a deployment console built from OneUI components and the kit.
//
//   Relay                          open the window and run until it is closed
//   Relay --dark                   start with the dark tokens
//   Relay --screen deployments     start on overview, deployments, services or settings
//   Relay --settings-dir <folder>  keep the person's choices in this folder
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

        // The person's choices (theme, accent, language) live in a file in their configuration folder. --settings-dir uses another folder, for a
        // test that must not touch the real one.
        const string appId = "dev.oneapp.relay";
        var stateDirectory = ArgValue(args, "--settings-dir");
        var settings = new SettingsStore<RelaySettings>(new FileSettingsStorage(stateDirectory ?? SettingsLocation.DefaultDirectory(appId)), RelayJson.Default.RelaySettings);
        if (settings.Value.Language is null)
        {
            // First run: the system's language if the app has it, kept from then on.
            settings.Update(s => s with { Language = Strings.Best(CultureInfo.CurrentUICulture.Name) });
        }

        var relay = new RelayApp(settings) { Screen = ArgValue(args, "--screen") ?? "overview" };
        // The router receives the system's ways back (a phone's back gesture, the mouse's back button, Alt+Left) and links that open the app (relay://deployments/d-4821).
        using var host = AppHost.Create(new AppOptions(relay)
        {
            Title = "Relay",
            AppId = appId,
            Width = width,
            Height = height,
            Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
            UseGpu = !headless,
            StateDirectory = stateDirectory,
            Router = relay.Router,
            UrlSchemes = ["relay"],
        });

        // The dark tokens are the app's own state: the person's choice when they made one, else the system's colour scheme (which they follow while the app runs); --dark forces them.
        if (args.Contains("--dark"))
        {
            relay.Dark = true;
        }
        else if (settings.Value.Dark is null)
        {
            relay.Dark = host.SystemAppearance.ColorScheme == ColorScheme.Dark;
            host.AppearanceChanged += a =>
            {
                if (settings.Value.Dark is null)
                {
                    relay.Dark = a.ColorScheme == ColorScheme.Dark;
                }
            };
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
