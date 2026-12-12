using Jotter;
using OneApp;
using OneApp.Editing;
using OneApp.Settings;
using OnePlatform;
using RecursiveAI.OneLite;

// Jotter: a title and a list of lines with undo and redo, saved to an OneLite database in the per-user data folder.
//
//   Jotter                 open the window
//   Jotter --db file.db    use this database file instead of the per-user one
//   Jotter --headless      no window or GPU; drive it through the development listener
/// <summary>The entry point is a method, not top-level statements, so the phone hosts can call it.</summary>
internal static class Program
{
    private const string AppId = "dev.oneapp.jotter";

    internal static int Main(string[] args)
    {
        var headless = args.Contains("--headless");
        var path = ArgValue(args, "--db") ?? Path.Combine(SettingsLocation.DataDirectory(AppId), "jotter.db");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);

        AppHost? host = null;
        var history = new UndoHistory();
        var page = new JotterPage(async () => await JotStore.OpenAsync(await Database.OpenAsync(path)), history)
        {
            // The window applies Ctrl+Z, Ctrl+Shift+Z and Ctrl+Y itself, after the focused field has had its own history.
            HostHandlesUndoKeys = true,
            ShowEditMenu = () => ShowEditMenu(host!),
        };
        host = AppHost.Create(new AppOptions(page)
        {
            Title = "Jotter",
            AppId = AppId,
            Width = 560,
            Height = 420,
            Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
            UseGpu = !headless,
        });
        using (host)
        {
            host.MainWindow.UndoHistory = history;
            host.Run();
        }

        return 0;
    }

    // Linux has no global menu bar, so the Edit menu is the page's own button opening a popup; the rows are the window's Undo and Redo as they stand.
    private static void ShowEditMenu(AppHost host)
    {
        var window = host.MainWindow;
        var b = window.BoundsOf("edit-menu") ?? (8, 8, 60, 28);
        host.ShowMenu(window, new Menu(window.UndoMenuItems()), (int)b.X, (int)(b.Y + b.H));
    }

    private static string? ArgValue(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
