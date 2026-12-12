using AccessibleDataApp;
using OneApp;

// A table, a list of links and a labelled field that buttons edit, to watch what a screen reader hears as a table cell changes, a row comes and goes,
// a link is added and a label is renamed.
//
//   AccessibleData              open the window
//   AccessibleData --rows 20000 the table has that many rows
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var host = AppHost.Create(new AppOptions(new DataPage(Rows(args)))
        {
            Title = "Accessible data",
            AppId = "dev.oneapp.accessibledata",
            Width = 640,
            Height = 560,
        });
        host.Run();
    }

    private static int Rows(string[] args)
    {
        var at = Array.IndexOf(args, "--rows");
        return at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 2;
    }
}
