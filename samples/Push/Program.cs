using OneApp;
using OnePlatform.Shell;

namespace PushSample;

/// <summary>
/// Push on a phone: registers for a token, shows it, and logs each message that arrives or is tapped. Every event is also printed as a
/// <c>push:</c> line (logcat on Android, the console on iOS) so a run can be checked without a screen.
/// </summary>
public static class Program
{
    /// <summary>Shows the page until the window closes.</summary>
    public static int Main(string[] args)
    {
        var page = new PushPage();
        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "OneApp Push",
            AppId = "dev.recursiveai.oneapp.push",
            Width = 420,
            Height = 800,
            Backend = args.Contains("--headless") ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
            // Opens the push service at start so the tap that launched the app arrives. The sender id is the Firebase project number (Android only).
            Push = new PushConfiguration { SenderId = Environment.GetEnvironmentVariable("PUSH_SENDER_ID") },
        });
        page.Attach(host);
        if (args.Contains("--register"))
        {
            page.Register();
        }

        host.Run();
        return 0;
    }
}
