using System.Diagnostics;
using OneApp.Rendering;
using OnePlatform;
using OneRender.Interaction;
using RecursiveAI.OneGpu;

namespace OneApp.Tests;

/// <summary>
/// The GPU presenter keeps what a swapchain image still holds and draws only what changed. Every frame it draws is compared byte for byte with a
/// full redraw of the same page. Needs a display the run owns (<c>ONEAPP_REAL_WINDOW=1</c>) and a Vulkan device.
/// </summary>
public sealed class GpuPartialPresentTests
{
    private const string Plain = "<style>body{margin:0;background:#fff;font:14px sans-serif}p{margin:0;padding:6px;border-bottom:1px solid #ddd}input{display:block;margin:8px;width:300px}</style>";
    private const string Hover = "<style>body{margin:0;background:#fff;font:14px sans-serif}p{margin:0;padding:6px;border-bottom:1px solid #ddd}p:hover{background:#dfe8ff}input{display:block;margin:8px;width:300px}</style>";

    private static string Rows(int n) => "<input id='f'>" + string.Concat(Enumerable.Range(0, n).Select(i => $"<p>row {i} lorem ipsum dolor sit amet</p>"));

    // The rows in a scroller that fills the window, as an app's list does.
    private static string Scroller(int n) => "<div style='height:100vh;overflow:auto'>" + Rows(n) + "</div>";

    // Plain content that still uses shadows, group opacity, a blend mode, rounded clips and a projected-free transform.
    private const string Effects = """
        <style>
        body{margin:0;background:#f4f4f8;font:14px sans-serif}
        .card{margin:12px;padding:12px;background:#fff;border-radius:12px;box-shadow:0 8px 24px rgba(0,0,0,.25),0 1px 2px rgba(0,0,0,.3)}
        .card:hover{box-shadow:0 14px 32px rgba(0,0,0,.35)}
        .fade{opacity:.6}
        .mix{background:#f80;mix-blend-mode:multiply;height:40px}
        .clip{overflow:hidden;border-radius:20px;height:60px;background:linear-gradient(#08f,#0f8)}
        .spin{transform:rotate(3deg)}
        </style>
        """;

    private static string EffectCards(int n, string extra) =>
        string.Concat(Enumerable.Range(0, n).Select(i => $"<div class='card{(i % 3 == 1 ? " fade" : "")}{(i % 4 == 2 ? " spin" : "")}'>card {i}<div class='mix'></div><div class='clip'>{extra}</div></div>"));

    private sealed class Run : IDisposable
    {
        private readonly GpuTexture?[] _reference = new GpuTexture?[1];
        public readonly AppHost Host;
        public readonly AppWindow Window;
        /// <summary>The largest difference in a channel that still counts as equal; 0 unless a case says why.</summary>
        public int Tolerance;
        public long Compared;
        public long Mismatched;
        public string? First;

        public Run(string html, double zoom, bool verifyFromStart = false)
        {
            AppWindow.GpuPresentModeOverride = PresentMode.Immediate;
            Host = AppHost.Create(new AppOptions(html)
            {
                Width = 1280,
                Height = 800,
                Backend = PlatformBackendKind.X11,
                UseGpu = true,
                Accessibility = AccessibilityMode.Off,
            });
            Window = Host.MainWindow;
            Assert.Equal(PresenterKind.Gpu, Window.Presenter.Kind);
            if (zoom != 1)
            {
                Window.Zoom = zoom;
            }

            Verify(verifyFromStart);
            Settle();
        }

        public void Verify(bool on) => Window.GpuAfterDraw = on ? Compare : null;

        private void Compare(GpuDevice device, GpuTexture image)
        {
            ref var reference = ref _reference[0];
            if (reference is null || reference.Width != image.Width || reference.Height != image.Height || reference.Format != image.Format)
            {
                reference?.Dispose();
                reference = device.CreateTexture(new TextureDesc(image.Width, image.Height, image.Format, TextureUsage.RenderTarget | TextureUsage.CopySource));
            }

            Host.Drawer.Draw(Window.Screen, reference, Window.Screen.Size.Scale);
            var a = new byte[image.Width * image.Height * 4];
            var b = new byte[a.Length];
            device.ReadTexture(image, 0, 0, a);
            device.ReadTexture(reference, 0, 0, b);
            Compared++;
            var bad = 0;
            for (var i = 0; i < a.Length; i++)
            {
                if (Math.Abs(a[i] - b[i]) > Tolerance && bad++ == 0)
                {
                    var px = i / 4;
                    First ??= $"frame {Compared} ({Window.GpuFrameCounts}): byte {i} (x {px % (int)image.Width}, y {px / (int)image.Width}) {a[i]} vs {b[i]}";
                }
            }

            Mismatched += bad;
        }

        /// <summary>The wall time, in milliseconds, of the loop turn that drew the last frame and the wait for the GPU to finish it.</summary>
        public double LastFrameMs;

        /// <summary>Runs the loop until the window shows a frame (or <paramref name="maxMs"/> pass); false when nothing was drawn.</summary>
        public bool Frame(int maxMs = 400)
        {
            var before = Window.PresentedFrames;
            var t = Stopwatch.StartNew();
            while (Window.PresentedFrames == before && t.ElapsedMilliseconds < maxMs)
            {
                var turn = Stopwatch.GetTimestamp();
                Host.Step(10);
                if (Window.PresentedFrames != before)
                {
                    Host.Device!.WaitIdle();
                    LastFrameMs = Stopwatch.GetElapsedTime(turn).TotalMilliseconds;
                    return true;
                }
            }

            return false;
        }

        public void Settle()
        {
            // A few frames fill every swapchain image once, so later frames have an age.
            for (var i = 0; i < 6; i++)
            {
                Window.Screen.Wheel(640, 400, 0, i % 2 == 0 ? 1 : -1);
                Frame(150);
            }
        }

        public void Dispose()
        {
            _reference[0]?.Dispose();
            Host.Dispose();
        }
    }

    private static bool CanRun(out string reason)
    {
        reason = "set ONEAPP_REAL_WINDOW=1 on a display the run owns (a GPU node under Xvfb)";
        return Environment.GetEnvironmentVariable("ONEAPP_REAL_WINDOW") == "1" && OperatingSystem.IsLinux();
    }

    private static string Reasons(Run r) => string.Join(",", r.Window.GpuFullReasons.Select(p => p.Key + ":" + p.Value));

    private static void Log(string line)
    {
        var path = Environment.GetEnvironmentVariable("ONEAPP_PROOF_OUT");
        if (path is not null)
        {
            File.AppendAllText(path, line + "\n");
        }
    }

    // One scenario as a person would drive it: returns the median wall time of a frame in milliseconds, with the GPU time of the passes.
    private static (double Wall, double Gpu, double Draw, double Present) Drive(Run r, string name, int steps, Action<int> act, bool caret = false)
    {
        var wall = new List<double>();
        var gpu = new List<double>();
        var draw = new List<double>();
        var present = new List<double>();
        for (var i = 0; i < steps; i++)
        {
            var t = Stopwatch.GetTimestamp();
            act(i);
            var acted = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            if (!r.Frame(caret ? 700 : 400))
            {
                continue;
            }

            wall.Add(acted + r.LastFrameMs);
            draw.Add(r.Window.GpuLastDrawMs);
            present.Add(r.Window.GpuLastPresentMs);
            var report = r.Host.Drawer.GraphReport();
            gpu.Add(report is null ? 0 : report.Passes.Sum(p => p.GpuMicroseconds ?? 0) / 1000.0);
        }

        Assert.True(wall.Count > 0, name + ": no frame was drawn");
        wall.Sort();
        gpu.Sort();
        draw.Sort();
        present.Sort();
        return (wall[wall.Count / 2], gpu[gpu.Count / 2], draw[draw.Count / 2], present[present.Count / 2]);
    }

    [Theory]
    [InlineData(1_000, 1.0)]
    [InlineData(1_000, 1.5)]
    [InlineData(1_000, 2.0)]
    [InlineData(20_000, 1.0)]
    [InlineData(20_000, 1.5)]
    [InlineData(20_000, 2.0)]
    [InlineData(100_000, 1.0)]
    [InlineData(100_000, 1.5)]
    [InlineData(100_000, 2.0)]
    public void WheelHoverAndTypingEqualAFullRedrawOnEveryFrame(int rows, double zoom)
    {
        Assert.SkipUnless(CanRun(out var why), why);
        var steps = rows >= 100_000 ? 10 : 24;
        var z = (float)zoom;

        // Pass 1 checks every frame against a full redraw; passes 2 and 3 time the full-frame path and the partial one without the check.
        foreach (var pass in new[] { "verify", "full", "partial" })
        {
            var partial = pass != "full";
            var verify = pass == "verify";
            var n = verify ? steps : Math.Max(steps / 2, 6);
            var damagePresent = false;
            var text = $"rows={rows} zoom={zoom} pass={pass}";

            using (var r = new Run(Hover + Rows(rows), zoom))
            {
                r.Window.GpuPartialDraw = partial;
                r.Verify(verify);
                var s = r.Window.Screen;
                s.Pointer(PointerAction.Move, 100 * z, 20 * z, 0);
                s.Pointer(PointerAction.Down, 100 * z, 20 * z, 0);
                s.Pointer(PointerAction.Up, 100 * z, 20 * z, 0);
                var typed = Drive(r, "typing", n, i => s.Text("x"));
                var caret = Drive(r, "caret", 4, _ => { }, caret: true);
                var hover = Drive(r, "hover", n, i => s.Pointer(PointerAction.Move, 200 + (i * 7), 80 + (i * 31 % 600), 0));
                text += $" typing={typed.Wall:F1}/{typed.Draw:F1}/{typed.Present:F1}/{typed.Gpu:F2} caret={caret.Wall:F1}/{caret.Draw:F1}/{caret.Present:F1}/{caret.Gpu:F2} hover={hover.Wall:F1}/{hover.Draw:F1}/{hover.Present:F1}/{hover.Gpu:F2}";
                Finish(r, verify, partial);
                text += $" [{Counts(r)}]";
            }

            using (var r = new Run(Plain + Rows(rows), zoom))
            {
                r.Window.GpuPartialDraw = partial;
                r.Verify(verify);
                var s = r.Window.Screen;
                var wheel = Drive(r, "wheel", n, i => s.Wheel(640, 400, 0, i % 20 < 14 ? 96 : -64));
                text += $" wheel={wheel.Wall:F1}/{wheel.Draw:F1}/{wheel.Present:F1}/{wheel.Gpu:F2} [{Counts(r)}]";
                damagePresent = r.Window.GpuSupportsDamage;
                Finish(r, verify, partial);
            }

            using (var r = new Run(Hover + Scroller(rows), zoom))
            {
                r.Window.GpuPartialDraw = partial;
                r.Verify(verify);
                var s = r.Window.Screen;
                var wheel = Drive(r, "scroller", n, i => s.Wheel(640, 400, 0, i % 20 < 14 ? 96 : -64));
                text += $" scroller={wheel.Wall:F1}/{wheel.Draw:F1}/{wheel.Present:F1}/{wheel.Gpu:F2} [{Counts(r)}]";
                Finish(r, verify, partial);
                if (partial)
                {
                    Assert.True(r.Window.GpuFrameCounts.Partial > 0, "no scroller frame was drawn inside its damage: " + Counts(r));
                }
            }

            Log(text + $" damagePresent={damagePresent} (medians: frame wall ms / CPU draw ms / present call ms / GPU pass ms)");
        }
    }

    private static string Counts(Run r) =>
        $"partial={r.Window.GpuFrameCounts.Partial} full={r.Window.GpuFrameCounts.Full} px={r.Window.GpuFrameCounts.PixelsDrawn / 1_000_000}M why={Reasons(r)} compared={r.Compared} bad={r.Mismatched} {r.First}";

    private static void Finish(Run r, bool verify, bool partial)
    {
        if (verify)
        {
            Assert.True(r.Compared > 0, "no frame was compared");
            Assert.True(r.Mismatched == 0, "a frame differs from a full redraw: " + r.First);
        }
        else if (partial)
        {
            Assert.True(r.Window.GpuFrameCounts.Partial > 0 || r.Window.GpuFrameCounts.Full > 0);
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void ShadowsOpacityBlendAndClipsEqualAFullRedraw(double zoom)
    {
        Assert.SkipUnless(CanRun(out var why), why);
        using var r = new Run(Effects + "<div style='height:100vh;overflow:auto'>" + EffectCards(80, "clip") + "</div>", zoom);
        r.Verify(true);
        var s = r.Window.Screen;
        Drive(r, "hover", 24, i => s.Pointer(PointerAction.Move, 100 + (i * 13), 60 + (i * 53 % 700), 0));
        Drive(r, "wheel", 24, i => s.Wheel(640, 400, 0, i % 12 < 8 ? 80 : -50));
        var c = r.Window.GpuFrameCounts;
        Log($"effects zoom={zoom} partialFrames={c.Partial} fullFrames={c.Full} reasons={Reasons(r)} compared={r.Compared} mismatched={r.Mismatched} {r.First}");
        Assert.True(r.Compared > 0);
        Assert.Equal(0, r.Mismatched);
        Assert.True(c.Partial > 0, "no frame was drawn inside its damage: " + c);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void BackdropFilterBlurAndDropShadowFallBackToAFullFrameAndStayEqual(double zoom)
    {
        Assert.SkipUnless(CanRun(out var why), why);
        var page = "<style>.bar{position:sticky;top:0;height:60px;background:rgba(255,255,255,.4);backdrop-filter:blur(8px);font:20px sans-serif}"
            + ".b{filter:blur(2px);margin:8px}.d{filter:drop-shadow(4px 6px 3px rgba(0,0,0,.5));background:#fc0;width:200px;height:40px;margin:8px}</style>"
            + Hover + "<div style='height:100vh;overflow:auto'><div class='bar'>sticky</div><div class='b'>blurred text</div><div class='d'>shadow</div>" + Rows(400) + "</div>";
        using var r = new Run(page, zoom);
        r.Verify(true);
        var s = r.Window.Screen;
        Drive(r, "hover", 16, i => s.Pointer(PointerAction.Move, 200 + (i * 7), 120 + (i * 41 % 600), 0));
        Drive(r, "wheel", 16, i => s.Wheel(640, 400, 0, i % 12 < 8 ? 80 : -50));
        var c = r.Window.GpuFrameCounts;
        Log($"blur zoom={zoom} partialFrames={c.Partial} fullFrames={c.Full} reasons={Reasons(r)} compared={r.Compared} mismatched={r.Mismatched} {r.First}");
        Assert.True(r.Compared > 0);
        Assert.Equal(0, r.Mismatched);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void AScrollAndAHoverInOneFrameEqualAFullRedraw(double zoom)
    {
        Assert.SkipUnless(CanRun(out var why), why);
        const string Box = "<style>.box{position:absolute;left:180px;top:60px;width:90px;height:40px;background:#fc0;border-radius:6px}.head{position:sticky;top:0;background:#eee;padding:4px}</style>";
        var pages = new[]
        {
            // A positioned box in a scroller of 20 000 rows (a sticky header would leave no move, and the frame would be drawn whole).
            Hover + Box + "<div style='position:relative;height:100vh;overflow:auto'><div class=box>box</div>" + Rows(20_000) + "</div>",
            // The document itself.
            Hover + Rows(2_000),
            // A scroller whose rows are layers.
            Hover + "<div style='height:100vh;overflow:auto'>" + string.Concat(Enumerable.Range(0, 2_000).Select(i => $"<p style='isolation:isolate;will-change:transform'>row {i} lorem ipsum</p>")) + "</div>",
        };
        foreach (var page in pages)
        {
            using var r = new Run(page, zoom, verifyFromStart: true);
            // The box's rounded corners are shaded from float positions: a scroll by whole pixels moves them exactly, but the shader's edge
            // coverage of a corner at another offset can differ by a few levels, so that page allows 6 of 255 in a channel; the rest is exact.
            r.Tolerance = ReferenceEquals(page, pages[0]) ? 6 : 0;
            r.Verify(true);
            var s = r.Window.Screen;
            Drive(r, "scroll+hover", 20, i =>
            {
                s.Wheel(640, 400, 0, i % 12 < 8 ? 96 : -64);
                s.Pointer(PointerAction.Move, 200 + (i * 7), 80 + (i * 31 % 600), 0);
            });
            var c = r.Window.GpuFrameCounts;
            Log($"scroll+hover zoom={zoom} partialFrames={c.Partial} fullFrames={c.Full} reasons={Reasons(r)} compared={r.Compared} mismatched={r.Mismatched} {r.First}");
            Assert.True(r.Compared > 0);
            Assert.True(r.Mismatched == 0, "a frame differs from a full redraw: " + r.First);
        }
    }
}
