using OneApp;
using OneApp.Kit;
using Updatable;

// An app that updates itself. Updatable            open the window; checks the manifest at OneAppUpdateUrl now and every six hours.
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var page = new UpdatePage();
        using var host = AppHost.Create(new AppOptions(page) { Title = "Updatable", AppId = "org.recursiveai.Updatable", Width = 560, Height = 360 });
        page.Attach(host);
        host.Run();
    }
}
