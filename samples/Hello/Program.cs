using System.Reflection;
using OneApp;
using OnePlatform;
using OneRender.Interaction;
using OneRender.Tree;

// A page with a heading, a counter button, a text field and a styled card, shown in a window.
//
//   Hello                      open the window and run until it is closed
//   Hello --self-check         headless: click, type, check the text, exit non-zero on a wrong answer (no GPU or display needed)
//   Hello --run-for <seconds>  run as a window for a while, then print how many loop turns and presented frames there were
//   Hello --drive <dir>        drive the window with synthetic input and save captures of the window, the GPU path and the rasterizer to <dir>
var count = 0;

void Wire(InteractivePage page)
{
    var counter = page.FindElement("counter");
    page.SetTextContent(counter, $"Clicked {count} times");
    page.Events.AddEventListener(EventTarget.Of(page.FindElement("count")), "click", _ =>
    {
        count++;
        page.SetTextContent(counter, $"Clicked {count} times");
    });
    page.Events.AddEventListener(EventTarget.Of(page.FindElement("name")), "input", _ =>
        page.SetTextContent(page.FindElement("echo"), "Hello, " + page.GetValue(page.FindElement("name")) + "!"));
}

string html;
using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Page.html")!)
using (var reader = new StreamReader(stream))
{
    html = reader.ReadToEnd();
}

var options = new AppOptions(html) { Title = "Hello", Width = 800, Height = 560, Setup = Wire };

if (args.Contains("--self-check"))
{
    return SelfCheck(HeadlessOptions());
}

if (args.Length >= 2 && args[0] == "--drive")
{
    return Drive(options, args[1]);
}

if (args.Length >= 2 && args[0] == "--run-for")
{
    // Runs like a normal window for a fixed time, then reports how often the loop woke and how many frames it presented.
    var until = DateTime.UtcNow.AddSeconds(double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
    using var timed = AppHost.Create(options);
    var steps = 0;
    while (DateTime.UtcNow < until && timed.Step((int)Math.Max(1, (until - DateTime.UtcNow).TotalMilliseconds)))
    {
        steps++;
    }

    Console.WriteLine($"steps={steps} presented={timed.PresentedFrames} pageCreations={timed.PageCreations}");
    return 0;
}

using var host = AppHost.Create(options);
host.Run();
return 0;

AppOptions HeadlessOptions() => new(html) { Title = "Hello", Width = 800, Height = 560, Setup = Wire, Backend = PlatformBackendKind.Headless, UseGpu = false };

static int SelfCheck(AppOptions o)
{
    using var host = AppHost.Create(o);
    host.Step(0);
    var inj = host.Platform.Injector;
    var id = host.Window.Id;
    var b = host.BoundsOf("count")!.Value;
    inj.PointerMove(id, b.X + b.W / 2, b.Y + b.H / 2);
    inj.PointerButton(id, MouseButton.Left, true);
    inj.PointerButton(id, MouseButton.Left, false);
    host.Step(0);
    var input = host.BoundsOf("name")!.Value;
    inj.PointerMove(id, input.X + 20, input.Y + 10);
    inj.PointerButton(id, MouseButton.Left, true);
    inj.PointerButton(id, MouseButton.Left, false);
    inj.Text(id, "Ada");
    host.Step(0);
    var ok = host.TextOf("counter") == "Clicked 1 times" && host.TextOf("name") == "Ada" && host.TextOf("echo") == "Hello, Ada!";
    var frame = host.CaptureRasterized();
    Console.WriteLine($"{(ok ? "ok" : "FAILED")}: counter='{host.TextOf("counter")}' name='{host.TextOf("name")}' echo='{host.TextOf("echo")}' frame={frame.Width}x{frame.Height}");
    return ok ? 0 : 1;
}

static int Drive(AppOptions o, string dir)
{
    using var host = AppHost.Create(o);
    host.Step(0);
    host.Step(100);
    var inj = host.Platform.Injector;
    var id = host.Window.Id;
    host.CaptureWindow().SavePng(Path.Combine(dir, "1-before.png"));
    var b = host.BoundsOf("count")!.Value;
    inj.PointerMove(id, b.X + b.W / 2, b.Y + b.H / 2);
    for (var i = 0; i < 3; i++)
    {
        inj.PointerButton(id, MouseButton.Left, true);
        inj.PointerButton(id, MouseButton.Left, false);
    }

    host.Step(0);
    var input = host.BoundsOf("name")!.Value;
    inj.PointerMove(id, input.X + 20, input.Y + 10);
    inj.PointerButton(id, MouseButton.Left, true);
    inj.PointerButton(id, MouseButton.Left, false);
    inj.Text(id, "Ada");
    host.Step(0);
    host.Step(50);
    host.CaptureWindow().SavePng(Path.Combine(dir, "2-after-window.png"));
    var gpu = host.CaptureGpu();
    var raster = host.CaptureRasterized();
    gpu.SavePng(Path.Combine(dir, "3-after-gpu-offscreen.png"));
    raster.SavePng(Path.Combine(dir, "4-after-rasterizer.png"));
    var d = CapturedFrame.Compare(gpu, raster, 8);
    Console.WriteLine($"counter='{host.TextOf("counter")}' name='{host.TextOf("name")}' presented={host.PresentedFrames} gpuVsRaster max={d.Max} mean={d.Mean:F3} share>8={d.ShareAbove:P2}");
    return 0;
}
