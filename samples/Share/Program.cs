using OneApp;

namespace ShareSample;

/// <summary>Two buttons that share through the system's share UI: some text with an address, and two files.</summary>
public static class Program
{
    /// <summary>Shows the page until the window closes.</summary>
    public static int Main(string[] args)
    {
        var page = new SharePage();
        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "OneApp Share",
            AppId = "dev.recursiveai.oneapp.share",
            Width = 420,
            Height = 640,
            OpenDocuments = true,
            Backend = args.Contains("--headless") ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
        });
        page.Attach(host);
        host.Run();
        return 0;
    }
}
