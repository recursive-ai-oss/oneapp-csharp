using OneApp.Kit.Gallery;
using OneUI.Components;
using OneUI.Components.Reference;

// Mounts the gallery on the reference document and writes it as HTML: KitGallery [--dark] [--show demo] [--out page.html] [--head head.html].
bool dark = args.Contains("--dark");
string? outPath = ArgValue("--out");
string head = ArgValue("--head") is { } h ? File.ReadAllText(h) : "";

var dom = new ReferenceDocument();
var ctx = new UiContext(dom);
dom.Context = ctx;
string? show = ArgValue("--show");
if (show is null)
{
    ctx.Mount(new KitGallery { Dark = dark });
}
else if (show.StartsWith("table", StringComparison.Ordinal) || show.StartsWith("scroll-area", StringComparison.Ordinal))
{
    // One data demo on its own page.
    ctx.Mount(new DataPage { Dark = dark, Show = show });
}
else if (show is "sheet" or "drawer" or "hover-card" or "context-menu" or "menubar" or "navigation-menu" or "command" or "command-dialog" or "combobox")
{
    // One of the menus, sheets or palettes, already open, on its own page.
    ctx.Mount(new GroupBPage { Dark = dark, Show = show });
}
else
{
    // One overlay, already open, on its own page.
    ctx.Mount(new OverlayPage { Dark = dark, Show = show });
}

string page = HtmlExport.ToPage(dom, dark, head);
if (outPath is null)
{
    Console.WriteLine($"gallery: {dom.QueryAll("*").Count} elements, {page.Length} characters of HTML ({(dark ? "dark" : "light")}); pass --out to write it");
}
else
{
    File.WriteAllText(outPath, page);
    Console.WriteLine($"wrote {outPath}: {dom.QueryAll("*").Count} elements");
}

return 0;

string? ArgValue(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
