using OneApp;

// Live regions for a screen reader: a polite one (aria-live), an assertive one (role alert), a status switched off, and a plain label. The
// text of the first two changes every few seconds, as a page does when it shows a message; point a UI Automation or AT-SPI client at the window.
//
//   LiveRegions    open the window
internal static class Program
{
    private const string Page = """
        <html><head><title>Live regions</title></head>
        <body style="font: 16px sans-serif; margin: 24px">
          <div id="ticker" aria-live="polite">ticker: 0</div>
          <div id="alert" role="alert">alert: 0</div>
          <div id="quiet" role="status" aria-live="off">quiet: idle</div>
          <button id="save">Save</button>
        </body></html>
        """;

    [STAThread]
    private static void Main()
    {
        using var host = AppHost.Create(new AppOptions(Page) { Title = "Live regions", AppId = "dev.oneapp.liveregions", Width = 420, Height = 220 });
        var started = Environment.TickCount64;
        var step = 0;
        while (host.Step(200))
        {
            // The page changes on the loop's own thread, between turns.
            if (Environment.TickCount64 - started > 4000 + (step * 2500) && step < 12)
            {
                var page = host.MainWindow.Page!;
                step++;
                page.SetTextContent(page.FindElement("ticker"), "ticker: " + step);
                page.SetTextContent(page.FindElement("alert"), "alert: " + step);
                host.MainWindow.Invalidate();
            }
        }
    }
}
