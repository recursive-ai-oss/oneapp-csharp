using OneFont;
using OneRender.Image;

namespace OneApp.Rendering;

/// <summary>
/// The pictures of colour glyphs that a font stores as pixels (<c>CBDT</c> and <c>sbix</c> strikes, OpenType <c>SVG </c> documents), registered in the
/// art atlas at the size they are drawn at. <c>COLR</c> glyphs are not here: the engine lowers them to ordinary display list items.
/// </summary>
/// <remarks>
/// A picture is made once per face, glyph and device pixel size (the size rounded up to whole pixels, at most 512). A bitmap strike far larger than the
/// glyph is averaged down to the drawn size first, so a 136 pixel strike drawn at 16 pixels takes a few hundred bytes and looks as smooth as the
/// CPU rasterizer's. The cache holds at most <see cref="MaxPictures"/> pictures and <see cref="MaxBytes"/> of pixels. When it is over either, the
/// least recently drawn pictures that were not drawn in the current frame are dropped until it is at three quarters of the budget, and the atlas frees
/// their textures; a glyph asked for again is made again. A glyph the font has no picture for is remembered (cheaply) so it is not asked for every frame.
/// Used on the UI thread only.
/// </remarks>
internal sealed class ColorGlyphCache
{
    /// <summary>The most pictures kept (the atlas holds 4096 resources in all).</summary>
    internal const int MaxPictures = 2048;

    /// <summary>The most pixel bytes kept, counting each picture once.</summary>
    internal const long MaxBytes = 24L * 1024 * 1024;

    private const int MaxMisses = 16384;
    private const int MaxPpem = 512;

    private readonly record struct Key(ulong Face, int Glyph, int Ppem);

    private sealed class Entry
    {
        public ColorGlyphArt? Art;
        public long Bytes;
        public long LastFrame;
    }

    private readonly ArtAtlas _art;
    private readonly Dictionary<Key, Entry> _entries = [];
    private readonly List<KeyValuePair<Key, Entry>> _scratch = [];
    private long _bytes;
    private int _pictures;

    /// <summary>Creates an empty cache over an atlas.</summary>
    /// <param name="art">The atlas the pictures are registered in.</param>
    public ColorGlyphCache(ArtAtlas art) => _art = art;

    /// <summary>Gets how many pictures are held.</summary>
    public int Count => _pictures;

    /// <summary>Gets the pixel bytes the held pictures take.</summary>
    public long Bytes => _bytes;

    /// <summary>Finds or makes the picture of a glyph.</summary>
    /// <param name="faceKey">Identifies the face.</param>
    /// <param name="face">The face.</param>
    /// <param name="glyphId">The glyph.</param>
    /// <param name="pixelsPerEm">Device pixels per em the glyph is drawn at.</param>
    /// <param name="frame">The current frame number; pictures drawn in it are never dropped.</param>
    /// <param name="art">The picture's atlas id and box.</param>
    /// <returns>False when the font has no picture for the glyph or it cannot be decoded.</returns>
    public bool TryGet(ulong faceKey, FontFace face, int glyphId, double pixelsPerEm, long frame, out ColorGlyphArt art)
    {
        var ppem = (int)Math.Clamp(Math.Ceiling(double.IsFinite(pixelsPerEm) ? pixelsPerEm : 1), 1, MaxPpem);
        var key = new Key(faceKey, glyphId, ppem);
        if (_entries.TryGetValue(key, out var known))
        {
            known.LastFrame = frame;
            art = known.Art.GetValueOrDefault();
            return known.Art is not null;
        }

        var entry = new Entry { LastFrame = frame };
        _entries[key] = entry;
        ColorGlyphPicture? picture = null;
        try
        {
            picture = ColorGlyphBitmaps.TryRasterize(face, glyphId, ppem);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or FormatException or OverflowException)
        {
            // A damaged table leaves the glyph undrawn, like a glyph the font has no picture for.
        }

        if (picture is not null)
        {
            var image = picture.Image;
            var width = image.Width;
            var height = image.Height;
            var pixels = image.Pixels;
            var targetW = Math.Max(1, (int)Math.Round(picture.WidthEm * ppem));
            var targetH = Math.Max(1, (int)Math.Round(picture.HeightEm * ppem));
            if (width >= 2 * targetW || height >= 2 * targetH)
            {
                pixels = BoxDownscale(pixels, width, height, targetW, targetH);
                (width, height) = (targetW, targetH);
            }

            var id = $"page-glyph:{faceKey:x16}:{glyphId:x4}:{ppem:x3}";
            try
            {
                _art.AddPixels(id, width, height, pixels);
                entry.Art = new ColorGlyphArt(id, width, height, picture.LeftEm, picture.TopEm, picture.WidthEm, picture.HeightEm);
                entry.Bytes = pixels.Length;
                _bytes += entry.Bytes;
                _pictures++;
            }
            catch (AtlasAssetException)
            {
                // Too large or the atlas is full: the glyph stays undrawn until the cache has room again.
                _entries.Remove(key);
            }
        }

        if (_pictures > MaxPictures || _bytes > MaxBytes)
        {
            Trim(frame);
        }
        else if (_entries.Count - _pictures > MaxMisses)
        {
            DropMisses();
        }

        art = entry.Art.GetValueOrDefault();
        return entry.Art is not null;
    }

    // Drops the least recently drawn pictures that were not drawn this frame, down to three quarters of the budget.
    private void Trim(long frame)
    {
        _scratch.Clear();
        foreach (var kv in _entries)
        {
            if (kv.Value.Art is not null && kv.Value.LastFrame < frame)
            {
                _scratch.Add(kv);
            }
        }

        _scratch.Sort(static (a, b) => a.Value.LastFrame.CompareTo(b.Value.LastFrame));
        foreach (var kv in _scratch)
        {
            if (_pictures <= MaxPictures * 3 / 4 && _bytes <= MaxBytes * 3 / 4)
            {
                break;
            }

            _art.Remove(kv.Value.Art!.Value.ArtId);
            _bytes -= kv.Value.Bytes;
            _pictures--;
            _entries.Remove(kv.Key);
        }

        _scratch.Clear();
    }

    private void DropMisses()
    {
        _scratch.Clear();
        foreach (var kv in _entries)
        {
            if (kv.Value.Art is null)
            {
                _scratch.Add(kv);
            }
        }

        foreach (var kv in _scratch)
        {
            _entries.Remove(kv.Key);
        }

        _scratch.Clear();
    }

    // Area average of the covered source pixels, weighted by coverage and alpha, as the CPU rasterizer scales a strike: sampling a few of the
    // pixels of a picture that is many times too large gives hard steps.
    private static byte[] BoxDownscale(byte[] src, int sw, int sh, int tw, int th)
    {
        var output = new byte[tw * th * 4];
        double kx = (double)sw / tw, ky = (double)sh / th;
        for (var y = 0; y < th; y++)
        {
            double y0 = y * ky, y1 = y0 + ky;
            for (var x = 0; x < tw; x++)
            {
                double x0 = x * kx, x1 = x0 + kx;
                double r = 0, g = 0, b = 0, a = 0, covered = 0;
                for (var sy = (int)y0; sy < Math.Min(sh, (int)Math.Ceiling(y1)); sy++)
                {
                    var wy = Math.Min(sy + 1, y1) - Math.Max(sy, y0);
                    for (var sx = (int)x0; sx < Math.Min(sw, (int)Math.Ceiling(x1)); sx++)
                    {
                        var w = wy * (Math.Min(sx + 1, x1) - Math.Max(sx, x0));
                        var p = ((sy * sw) + sx) * 4;
                        var alpha = src[p + 3] / 255.0 * w;
                        r += src[p] * alpha;
                        g += src[p + 1] * alpha;
                        b += src[p + 2] * alpha;
                        a += alpha;
                        covered += w;
                    }
                }

                if (a > 0 && covered > 0)
                {
                    var o = ((y * tw) + x) * 4;
                    output[o] = (byte)Math.Clamp((int)Math.Round(r / a), 0, 255);
                    output[o + 1] = (byte)Math.Clamp((int)Math.Round(g / a), 0, 255);
                    output[o + 2] = (byte)Math.Clamp((int)Math.Round(b / a), 0, 255);
                    output[o + 3] = (byte)Math.Clamp((int)Math.Round(a / covered * 255), 0, 255);
                }
            }
        }

        return output;
    }
}
