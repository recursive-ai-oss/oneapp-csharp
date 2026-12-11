using OnePlatform;
using OneRender.Interaction;
using Xunit;

namespace OneApp.Tests;

/// <summary>Pictures on the clipboard: pasted into a page as a file, copied out of the page by a listener, and copied from an img by the context menu.</summary>
public sealed class ClipboardImageTests
{
    private static byte[] Png(int width, int height, byte r, byte g, byte b)
    {
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < rgba.Length; i += 4)
        {
            (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = (r, g, b, 255);
        }

        return new CapturedFrame(width, height, rgba, "test").ToPng();
    }

    private static AppHost Open(string html, Action<InteractivePage>? setup = null)
    {
        var host = AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 420, Height = 300, Setup = setup });
        host.Step(0);
        return host;
    }

    private static void Pump(AppHost host)
    {
        for (var i = 0; i < 6; i++)
        {
            host.Step(25);
        }
    }

    private static void Chord(AppHost host, Key key)
    {
        var modifier = OperatingSystem.IsMacOS() ? Key.LeftMeta : Key.LeftControl;
        var input = host.Platform.Injector;
        input.Key(host.Window.Id, modifier, true);
        input.KeyPress(host.Window.Id, key);
        input.Key(host.Window.Id, modifier, false);
        Pump(host);
    }

    private static (float X, float Y) Center(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        return (b.X + (b.W / 2), b.Y + (b.H / 2));
    }

    [Fact]
    public void APictureAnotherProgramCopiedPastesAsAnImageFile()
    {
        var seen = new List<(string Name, string Type, long Size, byte[] Bytes)>();
        using var host = Open("<div id=\"ed\" contenteditable=\"true\" style=\"width:200px;height:60px\">x</div>", p =>
            p.Events.AddEventListener(p.DocumentTarget, "paste", e =>
            {
                foreach (var f in ((ClipboardEvent)e).ClipboardData!.Files)
                {
                    using var s = f.Open();
                    using var m = new MemoryStream();
                    s.CopyTo(m);
                    seen.Add((f.Name, f.Type, f.Size, m.ToArray()));
                }

                e.PreventDefault();
            }));
        var png = Png(5, 3, 200, 30, 30);
        Assert.True(host.Platform.Clipboard.SetImage(png));
        var (x, y) = Center(host, "ed");
        host.Platform.Injector.PointerMove(host.Window.Id, x, y);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, true);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, false);
        Pump(host);
        Chord(host, Key.V);
        var file = Assert.Single(seen);
        Assert.Equal("image/png", file.Type);
        Assert.Equal(png.Length, file.Size);
        Assert.Equal(png, file.Bytes);
    }

    [Fact]
    public void AnImageFileACopyListenerAddsGoesOnTheClipboardAsAPicture()
    {
        var png = Png(4, 4, 10, 120, 240);
        using var host = Open("<input id=\"box\" style=\"width:300px\" value=\"abc\">", p =>
            p.Events.AddEventListener(p.DocumentTarget, "copy", e =>
            {
                ((ClipboardEvent)e).ClipboardData!.AddFile(new DataTransferFile("shot.png", "image/png", png.Length, () => new MemoryStream(png)));
                e.PreventDefault();
            }));
        var (x, y) = Center(host, "box");
        host.Platform.Injector.PointerMove(host.Window.Id, x, y);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, true);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, false);
        Pump(host);
        Chord(host, Key.C);
        Assert.Equal(png, host.Platform.Clipboard.GetImage());
    }

    [Fact]
    public void TheContextMenuOfAnImgOffersCopyImageAndPutsItsPixelsOnTheClipboardAsPng()
    {
        var png = Png(8, 6, 0, 160, 0);
        var html = "<body style='margin:0'><img id='pic' style='position:absolute;left:20px;top:20px;width:80px;height:60px' src='data:image/png;base64," + Convert.ToBase64String(png) + "'><p id='t' style='position:absolute;left:200px;top:20px'>words</p></body>";
        using var host = Open(html);
        host.Step(0);
        host.Step(0);
        var (x, y) = Center(host, "pic");
        host.Platform.Injector.PointerMove(host.Window.Id, x, y);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Right, true);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Right, false);
        host.Step(0);
        host.Step(0);
        var menu = host.MainWindow.OpenEditMenu()!;
        var row = Assert.Single(menu.Rows);
        Assert.Equal("Copy Image", row.Label);
        Assert.True(row.Enabled);
        Assert.True(host.MainWindow.ChooseEditMenuRow(menu, row));
        host.Step(0);
        host.Step(0);
        var copied = host.Platform.Clipboard.GetImage();
        Assert.NotNull(copied);
        Assert.True(ImageSize(copied!, out var w, out var h));
        Assert.Equal((8, 6), (w, h));
    }

    private static bool ImageSize(byte[] png, out int w, out int h)
    {
        w = h = 0;
        if (png.Length < 24)
        {
            return false;
        }

        w = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        h = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        return true;
    }
}
