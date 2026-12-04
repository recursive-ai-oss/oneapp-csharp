using OneApp;
using OneApp.Kit.Gallery;
using OnePlatform;
using OneUI.Components;
using TodoSample;

// OneUI components in a native window.
//
//   Native [overlays|gallery|todo|tabs|edges]  (no view: the kit overlays page, which is what an installed copy shows) [--dark] [--seed N] [--headless]
//   Native <view> --export DIR     headless: draw once, write DIR/native.png (OneRender's rasterizer) and DIR/page.html (the document as the
//                                  components built it), for a look at the same page in a browser
//
// todo     the browser sample's todo list, compiled again for this window (--seed N starts it with N rows)
// tabs     the roving-focus tab strip with an inline SVG icon
// access   tabs, a menu, a table, a link, a labelled field and a toast, for checking a screen reader against
// calendar the kit's calendars and date pickers; --show date|range|chosen starts a picker open
// gallery  every kit component (the kit's Tabs take arrow keys)
// overlays the kit's overlays; --show NAME starts one open (dialog, alert-dialog, popover, dropdown-menu, dropdown-menu-radio, select, ...)
// edges    overlay triggers pinned against the window's edges, to see layers flip and shift
// --headless runs without a display or GPU; the app can then only be driven through its harness (ONEAPP_HARNESS)
string which = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) && !int.TryParse(a, out _) && a != ArgValue("--export") && a != ArgValue("--show")) ?? "overlays";
bool dark = args.Contains("--dark");
string? export = ArgValue("--export");
bool headless = args.Contains("--headless") || export is not null;

Component root = which switch
{
    "gallery" => new KitGallery { Dark = dark },
    "edges" => new EdgeDemo { Dark = dark },
    "calendar" => new CalendarGallery { Dark = dark, Show = ArgValue("--show") },
    "overlays" => new OverlayPage { Dark = dark, Show = ArgValue("--show") },
    "tabs" => new RovingTabs(),
    "access" => new AccessDemo(),
    "todo" => Todo(),
    _ => throw new ArgumentException($"Unknown view '{which}'; use todo, tabs, access, gallery, overlays, calendar or edges."),
};

TodoApp Todo()
{
    var todo = new TodoApp();
    if (ArgValue("--seed") is { } n && int.TryParse(n, out var count))
    {
        todo.Seed(count);
    }

    return todo;
}

using var host = AppHost.Create(new AppOptions(root)
{
    Title = $"OneApp components: {which}",
    AppId = "dev.oneapp.native",
    Width = which is "gallery" or "overlays" or "calendar" ? 1100 : 520,
    Height = which is "gallery" or "overlays" or "calendar" ? 800 : which == "edges" ? 420 : 480,
    Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
    UseGpu = !headless,
});

if (export is not null)
{
    host.Step(0);
    host.Step(0);
    Directory.CreateDirectory(export);
    host.CaptureRasterized().SavePng(Path.Combine(export, "native.png"));
    var doc = host.Page!.MutableDocument!;
    File.WriteAllText(Path.Combine(export, "page.html"), "<!DOCTYPE html>" + doc.SerializeNode(doc.DocumentElement));
    Console.WriteLine($"wrote {export}/native.png and page.html");
    return 0;
}

host.Run();
return 0;

string? ArgValue(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
