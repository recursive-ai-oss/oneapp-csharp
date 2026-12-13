using System.Diagnostics;
using OneApp.Rendering;
using OneRender.Painting;
using RecursiveAI.OneGpu;

namespace OneApp;

// The GPU presenter keeps what the swapchain image still holds (its age), moves kept pixels inside the image when the page scrolled, draws only
// the areas that changed in one walk of the display list, and tells the presentation engine which areas differ.
public sealed partial class AppWindow
{
    private readonly GpuDamageHistory _gpuHistory = new();
    private readonly List<PixelCopy> _gpuMoves = [];
    private readonly List<RectI> _gpuDraw = [];
    private readonly List<RectI> _gpuPresent = [];
    private GpuSwapchain? _gpuHistoryFor;
    private (uint Width, uint Height, float Scale) _gpuKey;

    /// <summary>Draws only what changed when the swapchain keeps its images; tests switch it off to compare with a full redraw each frame.</summary>
    internal bool GpuPartialDraw { get; set; } = true;

    /// <summary>Presents with this mode instead of the usual one (tests time frames without waiting for the display).</summary>
    internal static PresentMode? GpuPresentModeOverride { get; set; }

    /// <summary>Milliseconds the last frame spent recording its draw, on the CPU: the walk of the display list, the upload and the submit.</summary>
    internal double GpuLastDrawMs { get; private set; }

    /// <summary>Milliseconds the last present call took.</summary>
    internal double GpuLastPresentMs { get; private set; }

    /// <summary>Whether the swapchain takes damage rectangles with a present.</summary>
    internal bool GpuSupportsDamage { get; private set; }

    /// <summary>Called with the drawn image before it is presented; tests read it back here.</summary>
    internal Action<GpuDevice, GpuTexture>? GpuAfterDraw { get; set; }

    /// <summary>How often a frame was drawn whole, by reason (<c>age</c>, <c>whole-frame</c>, <c>large</c>, <c>reads-outside</c>, <c>off</c>); for tests.</summary>
    internal Dictionary<string, int> GpuFullReasons { get; } = [];

    /// <summary>Frames drawn inside their damage, and frames drawn whole, since the window opened.</summary>
    internal (int Partial, int Full, long PixelsDrawn) GpuFrameCounts { get; private set; }

    // Draws the frame into the acquired image and returns the areas to present (none: present the whole image).
    private GpuRect[] DrawGpuFrame(GpuDevice device, GpuSwapchain swapchain, GpuTexture backbuffer, bool grabbing)
    {
        var drawer = _host.Drawer;
        var scale = _screen.Size.Scale;
        var key = (backbuffer.Width, backbuffer.Height, scale);
        if (!ReferenceEquals(_gpuHistoryFor, swapchain) || key != _gpuKey)
        {
            _gpuHistory.Reset();
            _gpuHistoryFor = swapchain;
            _gpuKey = key;
        }

        var partial = _screen.TakePaintRegions(_paintRegions, out var copy) && !grabbing && !Window.IsTransparent;
        _gpuHistory.Add(partial, _paintRegions, copy);
        var w = (int)backbuffer.Width;
        var h = (int)backbuffer.Height;
        if (!GpuPartialDraw || !_gpuHistory.TryPlan(swapchain.BufferAge, w, h, _gpuMoves, _gpuDraw, _gpuPresent))
        {
            var why = GpuPartialDraw ? _gpuHistory.Refusal ?? "?" : "off";
            GpuFullReasons[why] = GpuFullReasons.GetValueOrDefault(why) + 1;
            var t0 = Stopwatch.GetTimestamp();
            drawer.Draw(_screen, backbuffer, scale);
            GpuLastDrawMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            GpuFrameCounts = (GpuFrameCounts.Partial, GpuFrameCounts.Full + 1, GpuFrameCounts.PixelsDrawn + ((long)w * h));
            return [];
        }

        if (_gpuMoves.Count > 0)
        {
            // Each move is its own submission, in order: a later one reads what an earlier one wrote.
            foreach (var m in _gpuMoves)
            {
                var a = m.Area;
                var enc = device.BeginCommands();
                enc.CopyTextureRegion(backbuffer, new GpuRect((uint)(a.X - m.Dx), (uint)(a.Y - m.Dy), (uint)a.Width, (uint)a.Height), (uint)a.X, (uint)a.Y);
                device.Submit(enc);
            }
        }

        var t1 = Stopwatch.GetTimestamp();
        var drawn = drawer.Draw(_screen, backbuffer, scale, _gpuDraw.ToArray());
        GpuLastDrawMs = Stopwatch.GetElapsedTime(t1).TotalMilliseconds;
        if (!drawn)
        {
            // The page reads outside the damage (a blur, a backdrop filter): the whole image was drawn and is presented whole.
            GpuFullReasons["reads-outside"] = GpuFullReasons.GetValueOrDefault("reads-outside") + 1;
            GpuFrameCounts = (GpuFrameCounts.Partial, GpuFrameCounts.Full + 1, GpuFrameCounts.PixelsDrawn + ((long)w * h));
            return [];
        }

        long pixels = 0;
        foreach (var r in _gpuDraw)
        {
            pixels += (long)r.Width * r.Height;
        }

        GpuFrameCounts = (GpuFrameCounts.Partial + 1, GpuFrameCounts.Full, GpuFrameCounts.PixelsDrawn + pixels);
        if (_gpuPresent.Count == 0)
        {
            return [new GpuRect(0, 0, 1, 1)];
        }

        var rects = new GpuRect[_gpuPresent.Count];
        for (var i = 0; i < rects.Length; i++)
        {
            var r = _gpuPresent[i];
            rects[i] = new GpuRect((uint)r.X, (uint)r.Y, (uint)r.Width, (uint)r.Height);
        }

        return rects;
    }
}
