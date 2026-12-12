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
        // Android gets its Firebase values on the command line (the launch intent's oneplatform.args) or from the environment.
        var fb = Array.IndexOf(args, "--firebase");
        var page = new PushPage();
        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "OneApp Push",
            AppId = "dev.recursiveai.oneapp.push",
            Width = 420,
            Height = 800,
            Backend = args.Contains("--headless") ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
            // Opens the push service at start so the tap that launched the app arrives. The Firebase values (Android only) come from the project's
            // google-services.json: project_number, mobilesdk_app_id, current_key and project_id.
            Push = new PushConfiguration
            {
                SenderId = fb >= 0 && fb + 4 < args.Length ? args[fb + 4] : Environment.GetEnvironmentVariable("PUSH_SENDER_ID"),
                FirebaseApplicationId = fb >= 0 && fb + 4 < args.Length ? args[fb + 1] : Environment.GetEnvironmentVariable("PUSH_FIREBASE_APP_ID"),
                FirebaseApiKey = fb >= 0 && fb + 4 < args.Length ? args[fb + 2] : Environment.GetEnvironmentVariable("PUSH_FIREBASE_API_KEY"),
                FirebaseProjectId = fb >= 0 && fb + 4 < args.Length ? args[fb + 3] : Environment.GetEnvironmentVariable("PUSH_FIREBASE_PROJECT_ID"),
            },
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
