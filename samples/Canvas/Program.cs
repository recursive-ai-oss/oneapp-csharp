using CanvasSample;
using OneApp;
using OnePlatform;

// A component that draws on a canvas.
//
//   Canvas                  open the window
//   Canvas --capture <png>  headless: draw, save the page as a PNG, exit
if (args.Length >= 2 && args[0] == "--capture")
{
    using var headless = AppHost.Create(new AppOptions(new CanvasDemo()) { Title = "Canvas", Width = 320, Height = 200, Backend = PlatformBackendKind.Headless, UseGpu = false });
    headless.Step(0);
    headless.Step(0);
    headless.CaptureRasterized().SavePng(args[1]);
    return 0;
}

using var host = AppHost.Create(new AppOptions(new CanvasDemo()) { Title = "Canvas", Width = 320, Height = 200 });
host.Run();
return 0;
