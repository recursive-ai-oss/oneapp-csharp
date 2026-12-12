using AccessibleDataApp;
using OneApp;

// A table, a list of links and a labelled field that buttons edit, to watch what a screen reader hears as a table cell changes, a row comes and goes,
// a link is added and a label is renamed.
//
//   AccessibleData    open the window
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var host = AppHost.Create(new AppOptions(new DataPage())
        {
            Title = "Accessible data",
            AppId = "dev.oneapp.accessibledata",
            Width = 640,
            Height = 560,
        });
        host.Run();
    }
}
