using OneApp.Kit.Gallery;
using OneUI.Components;
using OneUI.Components.Reference;

// Mounts the gallery on the reference document and writes it as HTML: KitGallery [--dark] [--out page.html] [--head head.html].
bool dark = args.Contains("--dark");
string? outPath = ArgValue("--out");
string head = ArgValue("--head") is { } h ? File.ReadAllText(h) : "";

var dom = new ReferenceDocument();
var ctx = new UiContext(dom);
dom.Context = ctx;
ctx.Mount(new KitGallery { Dark = dark });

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
