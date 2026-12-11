using OneApp;
using OnePlatform;
using OneRender.Interaction;
using OneRender.Tree;

// Pictures on the clipboard and power events, in one window:
//   - paste (Ctrl+V) an image copied by another program into the box: the page's paste listener receives it as a file, shows its type and size, and
//     writes its bytes to the file named by CLIPBOARD_POWER_OUT when that variable is set;
//   - copy (Ctrl+C) with a selection in the box: the page's copy listener puts the text and the picture on the clipboard together;
//   - right-click the picture and choose Copy Image to put it on the clipboard as PNG;
//   - sleep, wake, lock, idle (after 2 s without input) and power-source changes are listed as the app receives them.
var picture = new byte[64 * 40 * 4];
for (var y = 0; y < 40; y++)
{
    for (var x = 0; x < 64; x++)
    {
        var i = ((y * 64) + x) * 4;
        (picture[i], picture[i + 1], picture[i + 2], picture[i + 3]) = ((byte)(x * 4), (byte)(y * 6), 160, 255);
    }
}

var png = new CapturedFrame(64, 40, picture, "sample").ToPng();
var html = "<body style='margin:16px;font:16px sans-serif'>"
    + "<p id='picture-label'>Right-click the picture, then Copy Image:</p>"
    + "<img id='picture' width='128' height='80' src='data:image/png;base64," + Convert.ToBase64String(png) + "'>"
    + "<p>Paste an image here:</p>"
    + "<div id='box' contenteditable='true' style='width:360px;height:60px;border:1px solid #888;padding:4px'>click here, then Ctrl+V</div>"
    + "<p id='status'>nothing pasted yet</p><p id='power'>power: no events yet</p></body>";

var status = "nothing pasted yet";
var events = new List<string>();
AppHost? host = null;

void Show(InteractivePage page)
{
    page.SetTextContent(page.FindElement("status"), status);
    page.SetTextContent(page.FindElement("power"), "power: " + (events.Count == 0 ? "no events yet" : string.Join(", ", events)));
}

void Wire(InteractivePage page)
{
    Show(page);
    page.Events.AddEventListener(page.DocumentTarget, "copy", e =>
    {
        var data = ((ClipboardEvent)e).ClipboardData!;
        data.SetData("text/plain", "the picture");
        data.AddFile(new DataTransferFile("picture.png", "image/png", png.Length, () => new MemoryStream(png)));
        e.PreventDefault();
    });
    page.Events.AddEventListener(page.DocumentTarget, "paste", e =>
    {
        var data = ((ClipboardEvent)e).ClipboardData!;
        foreach (var file in data.Files)
        {
            using var stream = file.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            status = $"pasted {file.Name} {file.Type} {copy.Length} bytes";
            if (Environment.GetEnvironmentVariable("CLIPBOARD_POWER_OUT") is { Length: > 0 } path)
            {
                File.WriteAllBytes(path, copy.ToArray());
            }
        }

        Show(page);
        e.PreventDefault();
    });
}

host = AppHost.Create(new AppOptions(html) { Title = "Clipboard and power", Width = 520, Height = 420, Setup = Wire });
host.PowerChanged += change =>
{
    events.Add(change.Kind + (change.Source != PowerSource.Unknown ? ":" + change.Source : ""));
    if (host.Page is { } page)
    {
        Show(page);
    }
};

if ((host.PowerCapabilities & PowerCapabilities.UserIdle) != 0)
{
    host.Platform.Power.SetIdleThreshold(TimeSpan.FromSeconds(2));
}

if (args is ["--copy-proof", var seconds])
{
    // Selects the box's text and copies it with the keys, then keeps the window up so another program can read the clipboard.
    host.Step(0);
    host.Step(200);
    var input = host.Platform.Injector;
    var window = host.Window.Id;
    var box = host.BoundsOf("box")!.Value;
    input.PointerMove(window, box.X + 20, box.Y + 10);
    input.PointerButton(window, MouseButton.Left, true);
    input.PointerButton(window, MouseButton.Left, false);
    host.Step(0);
    var control = OperatingSystem.IsMacOS() ? Key.LeftMeta : Key.LeftControl;
    input.Key(window, control, true);
    input.KeyPress(window, Key.A);
    input.KeyPress(window, Key.C);
    input.Key(window, control, false);
    host.Step(0);
    host.Step(100);
    Console.WriteLine($"copied: text='{host.Platform.Clipboard.GetText()}' image={host.Platform.Clipboard.GetImage()?.Length} bytes");
    var until = DateTime.UtcNow.AddSeconds(double.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture));
    while (DateTime.UtcNow < until && host.Step(100))
    {
    }

    host.Dispose();
    return 0;
}

host.Run();
host.Dispose();
return 0;
