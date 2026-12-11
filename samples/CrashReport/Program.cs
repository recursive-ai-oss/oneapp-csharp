using OneApp;
using OnePlatform;

// How an app sees every unhandled exception and where the crash report goes. Runs without a display.
//
//   CrashReport background <folder>   a thread throws: the report is written, then the process ends
//   CrashReport ui <folder>           work on the UI thread throws and the app declines to go on: the report is written, then the process ends
//   CrashReport continue <folder>     the same exception, but the app chooses to keep running: no report, exit code 0
if (args.Length < 2)
{
    Console.Error.WriteLine("usage: CrashReport background|ui|continue <report folder>");
    return 2;
}

var mode = args[0];
using var host = AppHost.Create(new AppOptions("<h1>Crash report</h1>")
{
    Backend = PlatformBackendKind.Headless,
    UseGpu = false,
    AppId = "dev.oneapp.crashreport",
    CrashReportDirectory = args[1],
});
host.UnhandledException += (_, e) =>
{
    Console.WriteLine($"unhandled: {e.Source} {e.Exception.GetType().Name}: {e.Exception.Message} (can continue: {e.CanContinue})");
    e.Continue = mode == "continue";
};

switch (mode)
{
    case "background":
        new Thread(() => throw new InvalidOperationException("the worker failed")) { IsBackground = true }.Start();
        break;
    case "ui" or "continue":
        host.Post(() => throw new InvalidOperationException("the UI work failed"));
        break;
    default:
        Console.Error.WriteLine("unknown mode " + mode);
        return 2;
}

// A real app calls Run() and the window decides when to quit; here the loop stops itself.
var until = DateTime.UtcNow.AddSeconds(3);
host.Post(() => { });
while (DateTime.UtcNow < until && host.Step(50))
{
}

Console.WriteLine("still running");
return 0;
