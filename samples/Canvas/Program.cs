using CanvasSample;
using OneApp;
using OneImage;
using OneUI.Components;
using OnePlatform;

// A component that draws on a canvas.
//
//   Canvas                              open the window
//   Canvas --capture <png>              headless: draw, save the page as a PNG, exit
//   Canvas --stream <png>               the same for the canvas stream's feature sheet; also saves the two bitmaps next to it
//                                       (<png>.cells.png, <png>.opaque.png) and what the encoders answer
//   Canvas --serve                      the feature sheet in a headless window that keeps running, for the harness (click Encode, capture)
//   Canvas --diff <a.png> <b.png>       compares two 640x630 bitmaps cell by cell (160x90 cells, 4 columns) and prints the differences
if (args.Length == 3 && args[0] == "--diff")
{
    var a = Load(args[1]);
    var b = Load(args[2]);
    Console.WriteLine($"whole sheet: max {CapturedFrame.Compare(a, b, 16).Max}, mean {CapturedFrame.Compare(a, b, 16).Mean:0.000}, pixels over 16: {CapturedFrame.Compare(a, b, 16).ShareAbove:P2}");
    for (var row = 0; row < 7; row++)
    {
        for (var col = 0; col < 4; col++)
        {
            var d = CapturedFrame.Compare(Crop(a, col * 160, row * 90, 160, 90), Crop(b, col * 160, row * 90, 160, 90), 16);
            Console.WriteLine($"cell {col},{row}: max {d.Max}, mean {d.Mean:0.000}, pixels over 16: {d.ShareAbove:P2}");
        }
    }

    return 0;
}

if (args.Length == 1 && args[0] == "--serve")
{
    using var served = AppHost.Create(new AppOptions(new CanvasSheet()) { Title = "Canvas", Width = 660, Height = 740, Backend = PlatformBackendKind.Headless, UseGpu = false });
    served.Run();
    return 0;
}

if (args.Length >= 2 && args[0] is "--capture" or "--stream")
{
    var stream = args[0] == "--stream";
    var demo = stream ? null : new CanvasDemo();
    var sheet = stream ? new CanvasSheet() : null;
    Component page = stream ? sheet! : demo!;
    using var headless = AppHost.Create(new AppOptions(page) { Title = "Canvas", Width = stream ? 660 : 320, Height = stream ? 740 : 200, Backend = PlatformBackendKind.Headless, UseGpu = false });
    headless.Step(0);
    headless.Step(0);
    headless.CaptureRasterized().SavePng(args[1]);
    if (sheet is not null)
    {
        File.WriteAllBytes(args[1] + ".cells.png", sheet.Surface.ToBlobAsync("image/png").GetAwaiter().GetResult()!.Data);
        File.WriteAllBytes(args[1] + ".opaque.png", sheet.Opaque.ToBlobAsync("image/png").GetAwaiter().GetResult()!.Data);
        sheet.Encode();
        for (var i = 0; i < 20 && !sheet.Status.Contains("blob:", StringComparison.Ordinal); i++)
        {
            headless.Step(0);
            Thread.Sleep(50);
        }

        Console.WriteLine(sheet.Status);
    }

    return 0;
}

using var host = AppHost.Create(new AppOptions(new CanvasDemo()) { Title = "Canvas", Width = 320, Height = 200 });
host.Run();
return 0;

static CapturedFrame Load(string path)
{
    var image = Image.Load(path);
    return new CapturedFrame(image.Width, image.Height, ToBytes(image.ToArray<Rgba32>()), path);
}

static byte[] ToBytes(Rgba32[] px)
{
    var o = new byte[px.Length * 4];
    for (var i = 0; i < px.Length; i++)
    {
        (o[i * 4], o[(i * 4) + 1], o[(i * 4) + 2], o[(i * 4) + 3]) = (px[i].R, px[i].G, px[i].B, px[i].A);
    }

    return o;
}

static CapturedFrame Crop(CapturedFrame f, int x, int y, int w, int h)
{
    var o = new byte[w * h * 4];
    for (var j = 0; j < h; j++)
    {
        f.Rgba.Slice((((y + j) * f.Width) + x) * 4, w * 4).CopyTo(o.AsSpan(j * w * 4, w * 4));
    }

    return new CapturedFrame(w, h, o, "crop");
}
