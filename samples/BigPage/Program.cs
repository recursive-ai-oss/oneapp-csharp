using System.Globalization;
using System.Text;
using OneApp;
using OnePlatform;

// One text field above a long plain page (a standards-mode document: without a doctype the page is in quirks mode, where an edit lays the whole page out again), for measuring what typing, pointer moves and idling cost as the page grows.
//
//   BigPage --rows 100000     how many rows the page has (20000 by default)
//   BigPage --headless        no window or GPU; drive it through the development listener (`oneapp type`, `hover`, `status`)
//   BigPage --no-hover        leave out the row hover style, so a pointer move changes nothing the page shows
//   BigPage --accessibility   offer the page to assistive technology (AT-SPI, UI Automation, NSAccessibility) and focus the field, to watch a screen reader follow typing
//   BigPage --cpu             draw without the GPU
//   BigPage --probe           headless: print what a typed character, a backspace, a pointer move, a caret blink and ten idle seconds cost
int rows = 20_000;
int at = Array.IndexOf(args, "--rows");
if (at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int n))
{
    rows = n;
}

var html = new StringBuilder("<!DOCTYPE html><style>.r{margin:0}" + (args.Contains("--no-hover") ? "" : ".r:hover{background:#eee}") + "</style><body style=\"margin:0;font:14px/20px sans-serif\"><input id=\"f\"" + (args.Contains("--accessibility") ? " autofocus" : "") + " value=\"hello\" style=\"width:300px;height:24px;box-sizing:border-box\"><div>");
for (int i = 0; i < rows; i++)
{
    html.Append(CultureInfo.InvariantCulture, $"<p class=\"r\">row {i}</p>");
}

html.Append("</div></body>");
bool probe = args.Contains("--probe");
bool headless = probe || args.Contains("--headless");
using var host = AppHost.Create(new AppOptions(html.ToString())
{
    Title = "Big page",
    AppId = "dev.recursiveai.oneapp.bigpage",
    Width = 960,
    Height = 700,
    Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
    UseGpu = !headless && !args.Contains("--cpu"),
    Accessibility = args.Contains("--accessibility") ? AccessibilityMode.On : AccessibilityMode.Auto,
});
if (probe)
{
    Probe(host);
    return 0;
}

host.Run();
return 0;

// Milliseconds per operation: the injected input followed by the two loop turns the harness runs after it, averaged over 20 repeats (the first
// two are dropped as warm-up). CPU rows are process CPU time over the wall-clock window named.
static void Probe(AppHost host)
{
    host.Step(0);
    int id = host.Window.Id;
    var input = host.Platform.Injector;
    var box = host.BoundsOf("f")!.Value;
    input.PointerMove(id, box.X + 5, box.Y + 5);
    input.PointerButton(id, MouseButton.Left, true);
    input.PointerButton(id, MouseButton.Left, false);
    host.Step(0);
    host.Step(0);

    double Time(Action act, bool mean = false)
    {
        var all = new List<double>();
        for (int i = 0; i < 22; i++)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            act();
            host.Step(0);
            host.Step(0);
            if (i >= 2)
            {
                all.Add(sw.Elapsed.TotalMilliseconds);
            }
        }

        if (mean)
        {
            return all.Average();
        }

        all.Sort();
        return all[all.Count / 2];
    }

    int step = 0;
    Console.WriteLine($"char       {Time(() => input.Text(id, "k")):F3} ms");
    Console.WriteLine($"backspace  {Time(() => input.KeyPress(id, Key.Backspace)):F3} ms");
    // Each move lands on the next row, so the hovered element changes every time (mean, since a median would hide the moves that matter).
    Console.WriteLine($"move       {Time(() => input.PointerMove(id, 100 + (step * 7 % 300), 60 + (step++ * 20 % 600)), mean: true):F3} ms (mean, onto a new row each time)");
    double Cpu(int seconds)
    {
        var p = System.Diagnostics.Process.GetCurrentProcess();
        var t0 = p.TotalProcessorTime;
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < end)
        {
            host.Step(1000);
        }

        p.Refresh();
        return (p.TotalProcessorTime - t0).TotalMilliseconds;
    }
    Console.WriteLine($"blink      {Cpu(5):F0} ms cpu in 5 s (field focused, includes the page giving its memory back once)");
    Console.WriteLine($"blink later {Cpu(5):F0} ms cpu in the next 5 s");
    input.PointerMove(id, 600, 5);
    input.PointerButton(id, MouseButton.Left, true);
    input.PointerButton(id, MouseButton.Left, false);
    host.Step(0);
    host.Step(0);
    Console.WriteLine($"idle       {Cpu(10):F0} ms cpu in 10 s (nothing focused, includes the page giving its memory back once)");
    Console.WriteLine($"idle later {Cpu(10):F0} ms cpu in the next 10 s");
}

