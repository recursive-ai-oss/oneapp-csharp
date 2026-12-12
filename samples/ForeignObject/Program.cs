using System.Reflection;
using OneApp;
using OneRender.Interaction;
using OneRender.Tree;

namespace ForeignObjectSample;

/// <summary>
/// An SVG with a foreignObject that holds a text field and a button: the HTML inside takes the pointer and the keyboard like any other part of the page.
/// <code>
///   ForeignObject               open the window
///   ForeignObject --drive DIR   headless: click the field, type, click the button, and save a capture before and after into DIR
/// </code>
/// </summary>
public static class Program
{
    /// <summary>The entry point.</summary>
    public static int Main(string[] args)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Page.html")!;
        using var reader = new StreamReader(stream);
        var html = reader.ReadToEnd();
        if (args.Length == 2 && args[0] == "--drive")
        {
            return Drive(html, args[1]);
        }

        using var host = AppHost.Create(new AppOptions(html) { Title = "foreignObject", Width = 420, Height = 320, Setup = Wire });
        host.Run();
        return 0;
    }

    private static int Drive(string html, string dir)
    {
        using var host = AppHost.Create(new AppOptions(html) { Title = "foreignObject", Width = 420, Height = 320, Setup = Wire, Backend = OnePlatform.PlatformBackendKind.Headless, UseGpu = false });
        host.Step(0);
        host.CaptureRasterized().SavePng(Path.Combine(dir, "before.png"));
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        var field = host.BoundsOf("name")!.Value;
        inj.PointerMove(id, field.X + 10, field.Y + (field.H / 2));
        inj.PointerButton(id, OnePlatform.MouseButton.Left, true);
        inj.PointerButton(id, OnePlatform.MouseButton.Left, false);
        inj.Text(id, "Ada");
        host.Step(0);
        var button = host.BoundsOf("go")!.Value;
        inj.PointerMove(id, button.X + (button.W / 2), button.Y + (button.H / 2));
        inj.PointerButton(id, OnePlatform.MouseButton.Left, true);
        inj.PointerButton(id, OnePlatform.MouseButton.Left, false);
        host.Step(0);
        host.CaptureRasterized().SavePng(Path.Combine(dir, "after.png"));
        Console.WriteLine($"out='{host.TextOf("out")}'");
        return host.TextOf("out") == "Hello, Ada!" ? 0 : 1;
    }

    // The button greets whoever the field names. Runs every time the page is made, so it looks elements up fresh.
    private static void Wire(InteractivePage page) =>
        page.Events.AddEventListener(EventTarget.Of(page.FindElement("go")), "click", _ =>
            page.SetTextContent(page.FindElement("out"), "Hello, " + page.GetValue(page.FindElement("name")) + "!"));
}
