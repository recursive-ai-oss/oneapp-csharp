using OneApp;

// The entry point is a method, not top-level statements, so the Android build (`oneapp package --format apk`) can call it from the activity.
// The development harness (`oneapp run`, `oneapp click ...`) is on in Debug builds and compiled out of Release builds.
// `--headless` runs without a window or GPU, for driving the app through the harness only.
namespace MyApp;

/// <summary>The program.</summary>
public static class Program
{
    /// <summary>Shows the window until it closes.</summary>
    public static int Main(string[] args)
    {
        // The logic is created once here and handed to the page; see docs/app-structure.md in the OneApp repository.
        bool headless = args.Contains("--headless");

        using var host = AppHost.Create(new AppOptions(new MainPage { Greeter = new Greeter() })
        {
            Title = "MyApp",
            AppId = "dev.example.myapp",
            Width = 480,
            Height = 360,
            Backend = headless ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
            UseGpu = !headless,
        });

        host.Run();
        return 0;
    }
}
