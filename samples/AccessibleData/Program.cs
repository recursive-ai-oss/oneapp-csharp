using AccessibleDataApp;
using OneApp;

// A table, a list of links and a labelled field that buttons edit, to watch what a screen reader hears as a table cell changes, a row comes and goes,
// a link is added and a label is renamed.
//
//   AccessibleData              open the window
//   AccessibleData --rows 20000 the table has that many rows
//   AccessibleData --probe      headless: press Add row and Remove row (and Edit cell) a few times and print what each press cost, in milliseconds
//   AccessibleData --serve      headless with the accessibility bridge on, until killed: for a screen-reader client to drive (tools/AtspiRun/data.py)
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var probe = args.Contains("--probe");
        var serve = args.Contains("--serve");
        var started = System.Diagnostics.Stopwatch.StartNew();
        using var host = AppHost.Create(new AppOptions(new DataPage(Rows(args)))
        {
            Title = "Accessible data",
            AppId = "dev.oneapp.accessibledata",
            Width = 640,
            Height = 560,
            Backend = probe || serve ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
            UseGpu = !probe && !serve,
            Accessibility = args.Contains("--accessibility") || serve ? AccessibilityMode.On : AccessibilityMode.Auto,
        });
        if (serve)
        {
            host.Step(0);
            Console.WriteLine($"READY first-frame wall={started.Elapsed.TotalMilliseconds:F0}");
            while (true)
            {
                host.Step(20);
            }
        }

        if (probe)
        {
            Probe(host, started);
            return;
        }

        host.Run();
    }

    // Each press is an injected click on the button and the two loop turns after it, as the harness runs them; "OP" lines are what the press cost.
    private static void Probe(AppHost host, System.Diagnostics.Stopwatch started)
    {
        host.Step(0);
        host.Step(0);
        Console.WriteLine($"OP first-frame wall={started.Elapsed.TotalMilliseconds:F0}");
        var input = host.Platform.Injector;
        var id = host.Window.Id;
        foreach (var (button, presses) in new[] { ("add", 8), ("remove", 8), ("edit", 8), ("add", 8), ("remove", 8) })
        {
            var box = host.BoundsOf(button)!.Value;
            for (var i = 0; i < presses; i++)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                input.PointerMove(id, box.X + 5, box.Y + 5);
                input.PointerButton(id, OnePlatform.MouseButton.Left, true);
                input.PointerButton(id, OnePlatform.MouseButton.Left, false);
                host.Step(0);
                host.Step(0);
                Console.WriteLine($"OP {button} wall={sw.Elapsed.TotalMilliseconds:F1}");
            }
        }
    }

    private static int Rows(string[] args)
    {
        var at = Array.IndexOf(args, "--rows");
        return at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 2;
    }
}
