using OneApp;
using WindowEventsApp;

// Window and document events: resize the window, minimize it, print it (Ctrl+P) or press a key to watch the counters change.
//
//   WindowEvents    open the window
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var host = AppHost.Create(new AppOptions(new EventsPage()) { Title = "Window events", AppId = "dev.oneapp.windowevents", Width = 520, Height = 360 });
        host.Run();
    }
}
