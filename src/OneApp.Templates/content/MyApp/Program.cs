using MyApp;
using OneApp;

// The development harness (`oneapp run`, `oneapp click ...`) is on in Debug builds and compiled out of Release builds.
// `--headless` runs without a window or GPU, for driving the app through the harness only.
bool headless = args.Contains("--headless");

using var host = AppHost.Create(new AppOptions(new MainPage())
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
