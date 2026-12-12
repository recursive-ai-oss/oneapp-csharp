using OneApp;
using OnePlatform;
using OneRender.Interaction;
using Styled;

// Kit components styled by their caller, on a short page.
//
//   Styled                        open the window
//   Styled --dark                 the dark theme
//   Styled --capture <dir>        headless: type into the field, press Enter, click, and save window captures to <dir>
internal static class Program
{
    internal static int Main(string[] args)
    {
        bool dark = args.Contains("--dark");
        int c = Array.IndexOf(args, "--capture");
        string? dir = c >= 0 && c + 1 < args.Length ? args[c + 1] : null;
        using var host = AppHost.Create(new AppOptions(new StyledPage { Dark = dark })
        {
            Title = "Styled",
            AppId = "dev.oneapp.styled",
            Width = 640,
            Height = 520,
            Backend = dir is null ? PlatformBackendKind.Auto : PlatformBackendKind.Headless,
            UseGpu = dir is null,
        });
        if (dir is null)
        {
            host.Run();
            return 0;
        }

        host.Step(0);
        host.Step(100);
        host.CaptureRasterized().SavePng(Path.Combine(dir, dark ? "native-dark-1.png" : "native-light-1.png"));
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        var input = host.BoundsOf("name")!.Value;
        inj.PointerMove(id, input.X + 20, input.Y + 10);
        inj.PointerButton(id, MouseButton.Left, true);
        inj.PointerButton(id, MouseButton.Left, false);
        inj.Text(id, "Ada Lovelace");
        host.Step(0);
        host.Step(50);
        Console.WriteLine($"echo='{host.TextOf("echo")}' (maxlength 8 expected '8 / 8')");
        host.CaptureRasterized().SavePng(Path.Combine(dir, dark ? "native-dark-2.png" : "native-light-2.png"));
        return 0;
    }
}
