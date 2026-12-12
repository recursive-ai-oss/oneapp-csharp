using OneRender.Painting;

namespace OneApp;

/// <summary>
/// Works out what a GPU window must draw into a swapchain image that still holds an older frame. The image is <c>age</c> presents old, so it
/// lacks the changes of the last <c>age</c> frames: this keeps each frame's moved pixels and redrawn areas, replays the moves on the image and
/// collects the areas to draw again, carried along with the pixels they describe.
/// </summary>
internal sealed class GpuDamageHistory
{
    private const int Capacity = 8;
    private const int MaxRects = 8;

    private readonly List<Entry> _entries = [];

    private readonly record struct Entry(bool Full, RectI[] Strips, PixelCopy Copy);

    /// <summary>Why the last <see cref="TryPlan"/> said to draw the whole window: <c>age</c>, <c>whole-frame</c> or <c>large</c>.</summary>
    public string? Refusal { get; private set; }

    /// <summary>How many frames are remembered.</summary>
    public int Count => _entries.Count;

    /// <summary>Forgets everything: the next frame is drawn whole. Call when the target is replaced or resized.</summary>
    public void Reset() => _entries.Clear();

    /// <summary>Records the frame about to be drawn. <paramref name="regions"/> is what <c>PageScreen.TakePaintRegions</c> gave; <paramref name="partial"/> is false when the frame changes the whole window.</summary>
    public void Add(bool partial, IReadOnlyList<RectI> regions, PixelCopy copy)
    {
        _entries.Add(partial ? new Entry(false, StripsOf(regions, copy), copy) : new Entry(true, [], default));
        if (_entries.Count > Capacity)
        {
            _entries.RemoveAt(0);
        }
    }

    /// <summary>
    /// Plans the newest frame for an image of <paramref name="age"/>. False means draw the whole window. True fills <paramref name="moves"/>
    /// (copies to make in order, inside the image), <paramref name="draw"/> (the areas to draw, at most eight, clipped to the image) and
    /// <paramref name="present"/> (what differs from the frame the window shows, for a damage present; empty when nothing does).
    /// </summary>
    public bool TryPlan(int age, int width, int height, List<PixelCopy> moves, List<RectI> draw, List<RectI> present)
    {
        moves.Clear();
        draw.Clear();
        present.Clear();
        Refusal = null;
        if (age < 1 || age > _entries.Count)
        {
            Refusal = "age";
            return false;
        }

        var first = _entries.Count - age;
        for (var i = first; i < _entries.Count; i++)
        {
            if (_entries[i].Full)
            {
                Refusal = "whole-frame";
                return false;
            }
        }

        var dirty = new List<RectI>();
        for (var i = first; i < _entries.Count; i++)
        {
            var e = _entries[i];
            if (!e.Copy.IsEmpty)
            {
                var a = e.Copy.Area;
                var src = new RectI(a.X - e.Copy.Dx, a.Y - e.Copy.Dy, a.Width, a.Height);
                moves.Add(e.Copy);
                // What was stale in the source is stale where it lands.
                var n = dirty.Count;
                for (var k = 0; k < n; k++)
                {
                    var d = dirty[k];
                    var x0 = Math.Max(d.X, src.X);
                    var y0 = Math.Max(d.Y, src.Y);
                    var x1 = Math.Min(d.Right, src.Right);
                    var y1 = Math.Min(d.Bottom, src.Bottom);
                    if (x1 > x0 && y1 > y0)
                    {
                        dirty.Add(new RectI(x0 + e.Copy.Dx, y0 + e.Copy.Dy, x1 - x0, y1 - y0));
                    }
                }
            }

            dirty.AddRange(e.Strips);
        }

        foreach (var d in dirty)
        {
            var x0 = Math.Max(d.X, 0);
            var y0 = Math.Max(d.Y, 0);
            var x1 = Math.Min(d.Right, width);
            var y1 = Math.Min(d.Bottom, height);
            if (x1 > x0 && y1 > y0)
            {
                draw.Add(new RectI(x0, y0, x1 - x0, y1 - y0));
            }
        }

        Merge(draw);
        long area = 0;
        foreach (var r in draw)
        {
            area += (long)r.Width * r.Height;
        }

        if (area * 4 >= (long)width * height * 3)
        {
            Refusal = "large";
            return false;
        }

        var newest = _entries[^1];
        if (!newest.Copy.IsEmpty)
        {
            present.Add(newest.Copy.Area);
        }

        foreach (var s in newest.Strips)
        {
            var x0 = Math.Max(s.X, 0);
            var y0 = Math.Max(s.Y, 0);
            var x1 = Math.Min(s.Right, width);
            var y1 = Math.Min(s.Bottom, height);
            if (x1 > x0 && y1 > y0)
            {
                present.Add(new RectI(x0, y0, x1 - x0, y1 - y0));
            }
        }

        return true;
    }

    // Joins two rectangles when their union costs little more than the two, and keeps joining the cheapest pair until few are left. The
    // frame's own merge would let one thin edge strip swallow the window.
    private static void Merge(List<RectI> rects)
    {
        while (rects.Count > 1)
        {
            long best = long.MaxValue;
            int bi = -1, bj = -1;
            for (var i = 0; i < rects.Count; i++)
            {
                for (var j = i + 1; j < rects.Count; j++)
                {
                    var waste = Waste(rects[i], rects[j]);
                    if (waste < best)
                    {
                        best = waste;
                        bi = i;
                        bj = j;
                    }
                }
            }

            var a = rects[bi];
            var b = rects[bj];
            var sum = ((long)a.Width * a.Height) + ((long)b.Width * b.Height);
            if (rects.Count <= MaxRects && best > (sum / 8) + 2000)
            {
                return;
            }

            rects[bi] = Union(a, b);
            rects.RemoveAt(bj);
        }
    }

    private static RectI Union(RectI a, RectI b)
    {
        var x0 = Math.Min(a.X, b.X);
        var y0 = Math.Min(a.Y, b.Y);
        return new RectI(x0, y0, Math.Max(a.Right, b.Right) - x0, Math.Max(a.Bottom, b.Bottom) - y0);
    }

    private static long Waste(RectI a, RectI b)
    {
        var u = Union(a, b);
        return ((long)u.Width * u.Height) - ((long)a.Width * a.Height) - ((long)b.Width * b.Height);
    }

    // The parts of the regions the move did not cover, as the CPU presenter draws them.
    private static RectI[] StripsOf(IReadOnlyList<RectI> regions, PixelCopy copy)
    {
        var result = new List<RectI>();
        for (var index = 0; index < regions.Count; index++)
        {
            var region = regions[index];
            if (region.Width <= 0 || region.Height <= 0)
            {
                continue;
            }

            var c = copy.Area;
            // Changes that came after the scroll are drawn whole over the copy, not cut at it.
            if (copy.IsEmpty || index >= copy.WholeFrom || !(region.X < c.Right && c.X < region.Right && region.Y < c.Bottom && c.Y < region.Bottom))
            {
                result.Add(region);
                continue;
            }

            var cx0 = Math.Max(region.X, c.X);
            var cy0 = Math.Max(region.Y, c.Y);
            var cx1 = Math.Min(region.Right, c.Right);
            var cy1 = Math.Min(region.Bottom, c.Bottom);
            Span<RectI> strips =
            [
                new RectI(region.X, region.Y, region.Width, cy0 - region.Y),
                new RectI(region.X, cy1, region.Width, region.Bottom - cy1),
                new RectI(region.X, cy0, cx0 - region.X, cy1 - cy0),
                new RectI(cx1, cy0, region.Right - cx1, cy1 - cy0),
            ];
            foreach (var s in strips)
            {
                if (s.Width > 0 && s.Height > 0)
                {
                    result.Add(s);
                }
            }
        }

        return [.. result];
    }
}
