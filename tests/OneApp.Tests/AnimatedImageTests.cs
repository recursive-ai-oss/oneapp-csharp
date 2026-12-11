using System.Text;
using OneApp;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>Animated GIFs in a window: frames follow their delays on the app's clock, the loop sleeps between frames and when the picture ends, and a hidden window holds still.</summary>
public sealed class AnimatedImageTests
{
    private static readonly (byte R, byte G, byte B)[] Palette = [(255, 0, 0), (0, 200, 0), (0, 0, 255), (255, 255, 0)];

    // A GIF89a with a four colour palette in which every frame is one solid colour. A negative loop writes no NETSCAPE2.0 block (plays once).
    internal static byte[] Gif(int size, int loop, params (int Colour, int DelayCs)[] frames)
    {
        var o = new List<byte>();
        o.AddRange(Encoding.ASCII.GetBytes("GIF89a"));
        o.AddRange([(byte)size, (byte)(size >> 8), (byte)size, (byte)(size >> 8), 0x81, 0, 0]);
        foreach (var (r, g, b) in Palette)
        {
            o.AddRange([r, g, b]);
        }

        if (loop >= 0)
        {
            o.AddRange([0x21, 0xFF, 11]);
            o.AddRange(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
            o.AddRange([3, 1, (byte)loop, (byte)(loop >> 8), 0]);
        }

        foreach (var (colour, delay) in frames)
        {
            o.AddRange([0x21, 0xF9, 4, 0, (byte)delay, (byte)(delay >> 8), 0, 0]);
            o.AddRange([0x2C, 0, 0, 0, 0, (byte)size, (byte)(size >> 8), (byte)size, (byte)(size >> 8), 0, 2]);
            var lzw = Lzw(colour, size * size);
            for (var i = 0; i < lzw.Length; i += 255)
            {
                var n = Math.Min(255, lzw.Length - i);
                o.Add((byte)n);
                o.AddRange(lzw.AsSpan(i, n).ToArray());
            }

            o.Add(0);
        }

        o.Add(0x3B);
        return [.. o];
    }

    // Minimum code size 2: codes are three bits wide. A clear code every second pixel keeps the table from ever needing a fourth bit.
    private static byte[] Lzw(int colour, int pixels)
    {
        var bits = new List<(int Code, int Width)>();
        for (var i = 0; i < pixels; i++)
        {
            if (i % 2 == 0)
            {
                bits.Add((4, 3));
            }

            bits.Add((colour, 3));
        }

        bits.Add((5, 3));
        var bytes = new List<byte>();
        int acc = 0, have = 0;
        foreach (var (code, width) in bits)
        {
            acc |= code << have;
            have += width;
            while (have >= 8)
            {
                bytes.Add((byte)acc);
                acc >>= 8;
                have -= 8;
            }
        }

        if (have > 0)
        {
            bytes.Add((byte)acc);
        }

        return [.. bytes];
    }

    private sealed class Clock
    {
        public double Ms = 1000;
    }

    // The idle trim is a wake-up of its own; these tests are about what the picture asks for, so they run without it.
    private static AppHost Open(byte[] gif, Clock clock, string mime = "image/gif")
    {
        var html = "<body style='margin:0;background:#fff'><img id=g width=32 height=32 style='display:block' src=\"data:" + mime + ";base64," + Convert.ToBase64String(gif) + "\"></body>";
        var host = AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 64, Height = 64, IdleTrim = TimeSpan.Zero });
        host.TimeSource = () => clock.Ms;
        host.Step(0);
        return host;
    }

    private static (int R, int G, int B) Colour(AppHost host)
    {
        var f = host.CaptureRasterized();
        var i = ((10 * f.Width) + 10) * 4;
        return (f.Rgba[i], f.Rgba[i + 1], f.Rgba[i + 2]);
    }

    private static void Run(AppHost host, Clock clock, double ms)
    {
        // Frames the way the loop makes them: wake when the page asks, step to that time.
        var end = clock.Ms + ms;
        while (clock.Ms < end)
        {
            var next = host.MainWindow.NextWake(clock.Ms);
            clock.Ms = Math.Min(end, double.IsPositiveInfinity(next) ? end : Math.Max(next, clock.Ms + 1));
            host.Step(0);
        }
    }

    [Fact]
    public void FramesFollowTheirDelaysAndTheLoopEnds()
    {
        var clock = new Clock();
        // Red, green, blue at 100 ms each, played twice (the file asks for one repeat), then it rests on blue.
        using var host = Open(Gif(8, 1, (0, 10), (1, 10), (2, 10)), clock);
        Assert.Equal((255, 0, 0), Colour(host));
        Run(host, clock, 150);
        Assert.Equal((0, 200, 0), Colour(host));
        Run(host, clock, 100);
        Assert.Equal((0, 0, 255), Colour(host));
        Run(host, clock, 100);
        Assert.Equal((255, 0, 0), Colour(host));
        Run(host, clock, 1000);
        Assert.Equal((0, 0, 255), Colour(host));
        Assert.True(double.IsPositiveInfinity(host.MainWindow.NextWake(clock.Ms)), "a finished picture lets the loop sleep");
    }

    [Fact]
    public void AnApngPlaysLikeAGif()
    {
        // The same three frames, written as an animated PNG by the image library.
        var path = Path.Combine(Path.GetTempPath(), "oneapp-apng-" + Guid.NewGuid().ToString("N") + ".png");
        byte[] apng;
        try
        {
            OneImage.Image.Load(Gif(8, 1, (0, 10), (1, 10), (2, 10)), null, TestContext.Current.CancellationToken).Save(path, null, TestContext.Current.CancellationToken);
            apng = File.ReadAllBytes(path);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Contains("acTL", Encoding.Latin1.GetString(apng));
        Assert.Equal(3, OneImage.Image.Load(apng, null, TestContext.Current.CancellationToken).FrameCount);
        var clock = new Clock();
        using var host = Open(apng, clock, "image/png");
        Assert.Equal((255, 0, 0), Colour(host));
        Run(host, clock, 150);
        Assert.Equal((0, 200, 0), Colour(host));
        Run(host, clock, 100);
        Assert.Equal((0, 0, 255), Colour(host));
        Run(host, clock, 1500);
        Assert.Equal((0, 0, 255), Colour(host));
        Assert.True(double.IsPositiveInfinity(host.MainWindow.NextWake(clock.Ms)), "a finished picture lets the loop sleep");
    }

    [Fact]
    public void ThePictureWakesTheLoopOnlyWhenAFrameIsDue()
    {
        var clock = new Clock();
        using var host = Open(Gif(8, 0, (0, 50), (1, 50)), clock);
        var wake = host.MainWindow.NextWake(clock.Ms);
        Assert.InRange(wake - clock.Ms, 400, 600);
    }

    [Fact]
    public void APictureScrolledOutOfViewDoesNotWakeTheLoopUntilItComesBack()
    {
        var clock = new Clock();
        var gif = Convert.ToBase64String(Gif(8, 0, (0, 10), (1, 10), (2, 10)));
        var html = "<body style='margin:0;background:#fff'><div style='height:2000px'></div><img width=32 height=32 style='display:block' src=\"data:image/gif;base64," + gif + "\"></body>";
        using var host = AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 64, Height = 64, IdleTrim = TimeSpan.Zero });
        host.TimeSource = () => clock.Ms;
        host.Step(0);
        host.Step(0);
        Assert.True(double.IsPositiveInfinity(host.MainWindow.NextWake(clock.Ms)), "a picture far below the window leaves the loop asleep");
    }

    [Fact]
    public void AHiddenWindowHoldsTheFrameAndPlaysOnWhenShownAgain()
    {
        var clock = new Clock();
        using var host = Open(Gif(8, 0, (0, 10), (1, 10), (2, 10)), clock);
        host.MainWindow.Screen.PageHidden = true;
        Assert.True(double.IsPositiveInfinity(host.MainWindow.NextWake(clock.Ms)), "nothing animates while the window shows nothing");
        clock.Ms += 5000;
        host.Step(0);
        Assert.Equal((255, 0, 0), Colour(host));
        host.MainWindow.Screen.PageHidden = false;
        Assert.False(double.IsPositiveInfinity(host.MainWindow.NextWake(clock.Ms)));
        Run(host, clock, 120);
        Assert.Equal((0, 200, 0), Colour(host));
    }

    [Fact]
    public void LongPlaybackKeepsOnlyTheFramesInUseInTheAtlas()
    {
        var clock = new Clock();
        using var host = Open(Gif(8, 0, (0, 10), (1, 10), (2, 10), (3, 10)), clock);
        for (var i = 0; i < 40; i++)
        {
            Run(host, clock, 400);
        }

        // Two hundred and more loops later no more than the frame on show (and the one just before it) is held.
        Assert.InRange(host.Drawer.Images.ResidentFrames, 1, 2);
    }

    [Fact]
    public void TwoHundredLoopsOnTheGpuKeepTheTextureCountAndBytesFlat()
    {
        var clock = new Clock();
        // A picture wider than the atlas pages' limit takes a texture of its own for each frame it shows.
        var html = "<body style='margin:0;background:#fff'><img id=g width=640 height=40 style='display:block' src=\"data:image/gif;base64," + Convert.ToBase64String(Gif(640, 0, (0, 10), (1, 10), (2, 10), (3, 10))) + "\"></body>";
        using var host = AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = true, Width = 640, Height = 80 });
        Assert.SkipWhen(host.GpuUnavailable is not null, "no GPU device here: " + host.GpuUnavailable);
        host.TimeSource = () => clock.Ms;
        host.Step(0);
        long firstBytes = 0;
        for (var loop = 0; loop < 200; loop++)
        {
            for (var frame = 0; frame < 4; frame++)
            {
                clock.Ms += 100;
                host.Step(0);
                _ = host.MainWindow.CaptureGpu();
            }

            if (loop == 20)
            {
                firstBytes = host.Drawer.Art.StandaloneBytes;
            }
        }

        var lastBytes = host.Drawer.Art.StandaloneBytes;
        Assert.True(host.Drawer.GpuStandaloneTextures is >= 1 and <= 3, $"textures={host.Drawer.GpuStandaloneTextures} bytes={lastBytes} first={firstBytes} art={host.Drawer.Art.StandaloneCount} gpuFrames={host.Drawer.GpuFrames} resident={host.Drawer.Images.ResidentFrames}");
        Assert.Equal(firstBytes, lastBytes);
        Assert.InRange(lastBytes, 1, 3L * 640 * 640 * 4);
    }
}
