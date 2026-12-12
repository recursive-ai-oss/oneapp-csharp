using OneApp;
using OneApp.Kit.Gallery;
using OneUI.Components;
using OneUI.Components.Reference;

// Paints one of the kit gallery's demos with the native renderer (OneRender) and writes it as a PNG, next to the HTML the same document exports for a browser.
//
//   KitCapture --show <demo> [--dark] [--rtl] --out <file.png> [--html <file.html>] [--head <head.html>] [--width 1000] [--height 700]
//
// Without --show the whole gallery is captured. Overlay demos start open; see OverlayGallery.Show and GroupBGallery.Show for the names.
bool dark = args.Contains("--dark");
string? show = Arg("--show");
string? outPath = Arg("--out");
if (outPath is null)
{
    Console.Error.WriteLine("usage: KitCapture --show <demo> [--dark] [--rtl] --out <file.png> [--html <file.html>] [--head <head.html>] [--width 1000] [--height 700]");
    return 2;
}

int width = int.Parse(Arg("--width") ?? "1000", System.Globalization.CultureInfo.InvariantCulture);
int height = int.Parse(Arg("--height") ?? "700", System.Globalization.CultureInfo.InvariantCulture);
string head = Arg("--head") is { } h ? File.ReadAllText(h) : "";

var dom = new ReferenceDocument();
var ctx = new UiContext(dom);
dom.Context = ctx;
if (show is null)
{
    ctx.Mount(new KitGallery { Dark = dark });
}
else if (show is "kbd" or "empty" or "button-group" or "input-group" or "item" or "native-select" or "input-otp" or "aspect-ratio" or "resizable" or "carousel" or "field" or "typography" or "chart-area" or "chart-bar" or "chart-line" or "chart-pie" or "sidebar" or "sidebar-icon" or "bubble" or "message" or "marker" or "attachment" or "trace" or "code-block" or "direction" or "rtl" or "rtl-controls" or "rtl-nav" or "message-scroller" or "questionnaire")
{
    ctx.Mount(new GroupCPage { Dark = dark, Show = show, Rtl = args.Contains("--rtl") });
}
else if (show is "sheet" or "drawer" or "hover-card" or "context-menu" or "menubar" or "navigation-menu" or "command" or "command-dialog" or "combobox")
{
    ctx.Mount(new GroupBPage { Dark = dark, Show = show, Rtl = args.Contains("--rtl") });
}
else
{
    ctx.Mount(new OverlayPage { Dark = dark, Show = show, Rtl = args.Contains("--rtl") });
}

string page = HtmlExport.ToPage(dom, dark, head);
if (Arg("--html") is { } htmlPath)
{
    File.WriteAllText(htmlPath, page);
}

CapturedFrame frame = PageCapture.Rasterize(page, width, height);
frame.SavePng(outPath);
Console.WriteLine($"wrote {outPath} ({frame.Width}x{frame.Height})");
return 0;

string? Arg(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
