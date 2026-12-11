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
        if (args.Contains("--dir"))
        {
            return RunFolderInput(args);
        }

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

    // A folder input (webkitdirectory) is plain HTML here: the markup checker has no such attribute for components. Every file the person's
    // folder holds fills the input, and each change is printed.
    private static int RunFolderInput(string[] args)
    {
        const string html = "<main style=\"font:16px sans-serif;padding:16px\"><h1>Folder input</h1><input id=\"in-dir\" type=\"file\" webkitdirectory multiple></main>";
        using var host = AppHost.Create(new AppOptions(html)
        {
            Title = "OneApp Pickers",
            AppId = "dev.recursiveai.oneapp.pickers",
            Width = 420,
            Height = 800,
            Backend = args.Contains("--headless") ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
        });
        var seen = -1;
        while (host.Step(250))
        {
            var files = host.MainWindow.GetInputFiles("in-dir");
            if (files.Count != seen)
            {
                seen = files.Count;
                Console.WriteLine("pickers: folder input files=" + files.Count);
                foreach (var f in files)
                {
                    Console.WriteLine($"pickers:   {f.Name} length={f.Length} path={Path.GetRelativePath(Path.GetTempPath(), f.Path ?? "")}");
                }
            }
        }

        return 0;
    }
}
