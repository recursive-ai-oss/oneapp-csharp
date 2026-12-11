using OneApp;
using OneApp.Kit;
using Updatable;

// An app that updates itself. Updatable            open the window; checks the manifest at OneAppUpdateUrl now and every six hours.
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplyProofSettings();
        var page = new UpdatePage();
        using var host = AppHost.Create(new AppOptions(page) { Title = "Updatable", AppId = "org.recursiveai.Updatable", Width = 560, Height = 360 });
        page.Attach(host);
        host.Run();
    }

    // A packaged app started from the Start menu does not get its starter's environment. The update proofs write
    // NAME=value lines to .updatable-proof in the user's profile folder instead, and the app sets them here, before anything reads them.
    private static void ApplyProofSettings()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".updatable-proof");
        if (!File.Exists(file)) return;
        foreach (var line in File.ReadAllLines(file))
        {
            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0 && Environment.GetEnvironmentVariable(line[..eq]) is null) Environment.SetEnvironmentVariable(line[..eq], line[(eq + 1)..]);
        }
    }
}
