using OneApp;

namespace PhoneFormsSample;

/// <summary>A sign-up form with one control of each kind a phone user expects a system picker or keyboard for.</summary>
public static class Program
{
    /// <summary>Shows the form until the window closes.</summary>
    public static int Main(string[] args)
    {
        using var host = AppHost.Create(new AppOptions(new FormPage())
        {
            Title = "Phone Forms",
            AppId = "dev.recursiveai.oneapp.phoneforms",
            Width = 420,
            Height = 800,
            Backend = args.Contains("--headless") ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
        });
        host.Run();
        return 0;
    }
}
