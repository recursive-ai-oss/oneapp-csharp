using AccessibleApp;
using OneApp;

// A page of the common labelled controls, headings and landmarks, to look at the accessibility tree a screen reader gets.
//
//   Accessible    open the window
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var host = AppHost.Create(new AppOptions(new AccessiblePage())
        {
            Title = "Accessible",
            AppId = "dev.oneapp.accessible",
            Width = 640,
            Height = 720,
        });
        host.Run();
    }
}
