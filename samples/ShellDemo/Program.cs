using OneApp;
using OnePlatform;
using OnePlatform.DBus;
using OnePlatform.Shell;

// A window with the things a desktop app does around its page: a dialog, a keep-on-top overlay, a context menu, a tray icon, a
// notification, a file dialog, a global hotkey. One copy runs per login session; starting it again tells the first.
//
//   ShellDemo        run the app
//   ShellDemo --keep-above   run the app with its window asked to stay on top from the start (held until the window is shown on Wayland)
//   ShellDemo --headless     run the app on the headless backend, for a tool to drive through the development listener (menu_bar, tray, native_dialog)
//   ShellDemo --self-check   headless: open the windows and the menu without a display, exit non-zero on a wrong answer
// Where an unhandled error ends up on a desktop app without a console.
AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    File.WriteAllText(Path.Combine(Path.GetTempPath(), "shelldemo-crash.txt"), e.ExceptionObject.ToString());
var demo = new Demo();

AppOptions Options(bool headless) => new(Demo.MainHtml)
{
    Title = "Shell Demo",
    AppId = Demo.AppId,
    Width = 560,
    Height = 520,
    MinWidth = 420,
    MinHeight = 320,
    SingleInstance = !headless,
    Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
    UseGpu = !headless,
    Setup = demo.Wire,
    KeepAbove = args.Contains("--keep-above"),
};

if (args.Contains("--self-check"))
{
    return demo.SelfCheck(Options(headless: true));
}

using var host = AppHost.CreateOrActivate(Options(headless: args.Contains("--headless")), args);
if (host is null)
{
    Console.WriteLine("Another instance is running; it was told.");
    return 0;
}

demo.Start(host);
host.Run();
return 0;
