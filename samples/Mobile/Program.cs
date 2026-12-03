using OneApp;

namespace MobileSample;

/// <summary>The entry point. On Android the native activity calls <see cref="Main"/> on the app's own thread; on a desktop it is the usual one.</summary>
public static class Program
{
    /// <summary>Shows the page until the window closes (the back gesture, on a phone).</summary>
    public static int Main(string[] args)
    {
        var headless = args.Contains("--headless");
        using var host = AppHost.Create(new AppOptions(new MainPage())
        {
            Title = "OneApp Mobile",
            AppId = "dev.example.mobile",
            Width = 420,
            Height = 800,
            Backend = headless ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
            UseGpu = !headless,
        });
        host.Run();
        return 0;
    }
}
