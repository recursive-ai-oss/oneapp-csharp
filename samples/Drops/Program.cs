using DropsApp;
using OneApp;

// Drag and drop with other programs: drop files, text or links on the zone to see what the page receives; drag the item out to a file manager or
// another window to hand it a file and some text.
//
//   Drops    open the window
internal static class Program
{
    // Windows takes drops only on a single-threaded apartment.
    [STAThread]
    private static void Main()
    {
        var path = Path.Combine(Path.GetTempPath(), "oneapp-drops-sample.txt");
        File.WriteAllText(path, "A file made by the Drops sample.\n");
        var page = new DropsPage { ItemPath = path };
        using var host = AppHost.Create(new AppOptions(page) { Title = "Drops", AppId = "dev.oneapp.drops", Width = 520, Height = 420 });
        host.Run();
    }
}
