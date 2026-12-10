using FormsApp;
using OneApp;
using OneRender.Interaction;

// Form controls that need the system, and the data the page's events carry: choose files with the system's chooser, drop files from another
// program, copy and paste with HTML.
//
//   Forms    open the window
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var page = new FormsPage();
        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "Forms",
            AppId = "dev.oneapp.forms",
            Width = 520,
            Height = 520,
            // A listener on the page itself, below the component handlers: it sees the same events with the engine's own data.
            Setup = p =>
            {
                p.Events.AddEventListener(p.DocumentTarget, "change", e =>
                {
                    if (e.Target.IsElement && p.GetFiles(e.Target.Node) is { Count: > 0 } files)
                    {
                        page.Add("files: " + string.Join(", ", files.Select(f => $"{f.Name} {f.Size} {f.Type}")));
                    }
                });
                p.Events.AddEventListener(p.DocumentTarget, "drop", e =>
                {
                    if (e is DragEvent { DataTransfer: { } data })
                    {
                        page.Add("raw drop: " + string.Join(", ", data.Files.Select(f => f.Name)));
                    }
                });
            },
        });
        host.Run();
    }
}
