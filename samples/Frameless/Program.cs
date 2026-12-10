using FramelessApp;
using OneApp;

// A window with no frame: the page draws its own title bar, marks it as the place to grab (--app-region: drag) and its buttons as clickable
// (no-drag). The window remembers where it was and how large between runs.
//
//   Frameless    open the window; drag the bar, double-click it, drag the border, use the buttons
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var page = new FramelessPage();
        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "Frameless",
            AppId = "dev.oneapp.frameless",
            Width = 560,
            Height = 380,
            MinWidth = 320,
            MinHeight = 200,
            Frameless = !OperatingSystem.IsMacOS() || Environment.GetEnvironmentVariable("FRAMELESS_ON_MAC") == "1",
            RememberPlacement = true,
        });
        page.Attach(host.MainWindow);
        host.Run();
    }
}
