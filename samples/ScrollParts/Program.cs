using OneApp;

// A scroll container with scroll buttons and scroll markers (CSS Overflow 5), to watch what a screen reader hears: the marker group as a tab list of
// tabs, the buttons, and the selected tab following the scroll.
//
//   ScrollParts            open the window
//   ScrollParts --links    the markers as links in a navigation (the default mode) instead of tabs
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var mode = args.Contains("--links") ? "before" : "before tabs";
        var html = "<!DOCTYPE html><html><head><title>Scroll parts</title><style>"
            + "body{margin:0;font:14px/20px sans-serif}"
            + "#s{position:absolute;left:20px;top:44px;width:200px;height:100px;overflow:auto;border:1px solid #000;scroll-marker-group:" + mode + "}"
            + "#s::scroll-marker-group{position:absolute;left:20px;top:10px;display:flex;gap:4px;height:24px}"
            + "#s::scroll-button(block-start){content:\"Up\";position:absolute;left:240px;top:44px;width:40px;height:24px;box-sizing:border-box}"
            + "#s::scroll-button(block-end){content:\"Down\";position:absolute;left:240px;top:120px;width:40px;height:24px;box-sizing:border-box}"
            + "#s div{height:80px;background:#cde}#s div:nth-child(even){background:#edc}"
            + "#s div::scroll-marker{display:block;min-width:20px;height:20px;background:#888}"
            + "#s div:nth-child(1)::scroll-marker{content:\"One\"}#s div:nth-child(2)::scroll-marker{content:\"Two\"}"
            + "#s div:nth-child(3)::scroll-marker{content:\"Three\"}#s div:nth-child(4)::scroll-marker{content:\"Four\"}"
            + "#s div::scroll-marker:target-current{background:#e00}"
            + "</style></head><body><div id=\"s\"><div>a</div><div>b</div><div>c</div><div>d</div></div></body></html>";
        using var host = AppHost.Create(new AppOptions(html)
        {
            Title = "Scroll parts",
            AppId = "dev.oneapp.scrollparts",
            Width = 420,
            Height = 240,
            Accessibility = AccessibilityMode.On,
        });
        host.Run();
    }
}
