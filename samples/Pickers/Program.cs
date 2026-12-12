using OneApp;

namespace PickersSample;

/// <summary>
/// The system file pickers and notifications on a phone or a desktop, through one set of calls: <c>AppShell.PickFilesAsync</c>,
/// <c>PickSaveFileAsync</c>, <c>PickFolderAsync</c>, <c>NotifyAsync</c> and the page's own <c>&lt;input type=file&gt;</c>.
/// </summary>
public static class Program
{
    /// <summary>Shows the page until the window closes.</summary>
    public static int Main(string[] args)
    {
        var page = new PickersPage();
        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "OneApp Pickers",
            AppId = "dev.recursiveai.oneapp.pickers",
            Width = 420,
            Height = 800,
            Backend = args.Contains("--headless") ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
        });
        page.Attach(host);
        host.Run();
        return 0;
    }
}
