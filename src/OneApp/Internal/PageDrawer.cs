using System.Numerics;
using System.Runtime.Intrinsics;
using OneApp.Rendering;
using OneRender.Fonts;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OnePlatform;
using OneRender.Painting;
using RecursiveAI.OneGpu;

namespace OneApp;

/// <summary>
/// Everything that turns a page into pixels and does not depend on a window: the fonts, the atlases, the page renderer per target format and the
/// render graph. The device is optional so the rasterizer path works without a GPU.
/// </summary>
internal sealed class PageDrawer : IDisposable
{
    private readonly Dictionary<GpuFormat, PageRenderer> _renderers = [];
    private readonly PageScopes _scopes = new();
    private RenderGraph? _graph;
    private int _frame = 1;

    public PageDrawer(GpuDevice? device, IReadOnlyList<byte[]> extraFonts, SystemFontIndex? systemFonts = null)
    {
        Device = device;
        Library = new FontLibrary();
        Fonts = new PageFonts(Library, systemFonts);
        foreach (var face in DefaultFonts.Faces)
        {
            Fonts.Add(face.ReadAllBytes(), face.Family);
        }

        for (var i = 0; i < extraFonts.Count; i++)
        {
            try
            {
                Fonts.Add(extraFonts[i]);
            }
            catch (Exception ex) when (ex is OneFont.FontFormatException or TextLimitException)
            {
                // One unusable file must not take the app down: a font the engine cannot read (for example a colour bitmap font with no outline
                // table at all) is skipped, and the page falls back to the faces that did load.
                Console.Error.WriteLine($"oneapp: AppOptions.Fonts[{i}] ({extraFonts[i].Length} bytes) was skipped: {ex.Message}");
                SkippedFonts.Add(i);
            }
        }

        // Last, so they only supply characters no family the page names has (key symbols, arrows, scripts the app's packages add).
        Fonts.AddFallbackFaces();

        Glyphs = new GlyphAtlas(Library);
        Art = new ArtAtlas();
        Images = new PageImages(Art);
    }

    public GpuDevice? Device { get; }

    /// <summary>Indexes in <see cref="AppOptions.Fonts"/> of the files that could not be loaded.</summary>
    public List<int> SkippedFonts { get; } = [];

    public FontLibrary Library { get; }

    public PageFonts Fonts { get; }

    public GlyphAtlas Glyphs { get; }

    public ArtAtlas Art { get; }

    public PageImages Images { get; }

    /// <summary>What plays the pages' <c>video</c> and <c>audio</c> elements; null leaves them empty.</summary>
    public OneRender.Interaction.IMediaHost? Media { get; set; }

    /// <summary>How many standalone (large picture) textures the GPU holds for pages right now; for checking that nothing piles up.</summary>
    internal int GpuStandaloneTextures => _renderers.Values.Sum(r => r.Textures.StandaloneCount);

    /// <summary>Frames drawn on the GPU so far.</summary>
    public int GpuFrames => _frame - 1;

    // The device's idle blocks go back whenever a page trims; the GPU holds them for the next change just as the page does.
    private PageScreen WithTrim(PageScreen screen)
    {
        if (Device is { } device)
        {
            screen.GpuTrim = device.TrimMemory;
        }

        return screen;
    }

    public PageScreen CreateScreen(string html, Action<InteractivePage>? setup, ScrollbarMode scrollbars = ScrollbarMode.Classic, StylesheetSource? sheets = null, IImageSource? imageSource = null, bool wrapTab = true, Func<DocumentRequest, DocumentAnswer>? documents = null, IReadOnlyList<IDocumentConverter>? converters = null, TimeSpan idleTrim = default, OneRender.Forms.FormTheme formTheme = OneRender.Forms.FormTheme.Desktop) =>
        WithTrim(PageScreen.FromHtml(html, new PageOptions(Fonts)
        {
            Images = Images,
            Scrollbars = scrollbars,
            FormTheme = formTheme,
            WrapTabNavigation = wrapTab,
            IdleTrim = idleTrim,
            BaseUrl = sheets?.BaseUrl,
            StylesheetBytes = sheets?.Bytes,
            Documents = documents,
            DocumentConverters = converters,
            Media = Media,
            ImageSource = imageSource,
            Setup = setup is null ? null : s => setup(s.Interactive!),
        }));

    public PageScreen CreateScreen(OneApp.Components.ComponentHost components, Action<InteractivePage>? setup, ScrollbarMode scrollbars = ScrollbarMode.Classic, StylesheetSource? sheets = null, IImageSource? imageSource = null, bool wrapTab = true, Func<DocumentRequest, DocumentAnswer>? documents = null, IReadOnlyList<IDocumentConverter>? converters = null, TimeSpan idleTrim = default, OneRender.Forms.FormTheme formTheme = OneRender.Forms.FormTheme.Desktop) =>
        WithTrim(PageScreen.FromComponents(components, new PageOptions(Fonts)
        {
            Images = Images,
            Scrollbars = scrollbars,
            FormTheme = formTheme,
            WrapTabNavigation = wrapTab,
            IdleTrim = idleTrim,
            BaseUrl = sheets?.BaseUrl,
            StylesheetBytes = sheets?.Bytes,
            Documents = documents,
            DocumentConverters = converters,
            Media = Media,
            ImageSource = imageSource,
            Setup = setup is null ? null : s => setup(s.Interactive!),
        }));

    /// <summary>What the render graph ran for the last frame, with the GPU time of each pass once the frame has finished.</summary>
    internal RenderGraphReport? GraphReport() => _graph?.Describe();

    /// <summary>
    /// Draws the screen onto a render-target texture over white, in the texture's own size. With <paramref name="damage"/> only those device
    /// rectangles are drawn and the rest of the texture is kept.
    /// </summary>
    /// <returns>False when <paramref name="damage"/> was given but the page was drawn whole because something in it reads outside the rectangles.</returns>
    public bool Draw(PageScreen screen, GpuTexture target, float scale, RectI[]? damage = null)
    {
        var device = Device ?? throw new InvalidOperationException("There is no GPU device.");
        if (!_renderers.TryGetValue(target.Format, out var renderer))
        {
            renderer = PageRenderer.Create(device, target.Format, Glyphs, Art);
            _renderers[target.Format] = renderer;
        }

        _graph ??= new RenderGraph(device);
        _graph.BeginFrame();
        var handle = _graph.ImportTexture("target", target);
        // Outside the safe area (under the system bars) the page's canvas colour shows, as the window background does for a browser.
        var inset = screen.OriginX != 0 || screen.OriginY != 0 || screen.FrameSize != (screen.Size.Width, screen.Size.Height);
        var canvas = inset ? screen.CanvasColor() : ((byte)255, (byte)255, (byte)255);
        var clearColor = new Vector4(Linear(canvas.Item1), Linear(canvas.Item2), Linear(canvas.Item3), 1f);
        renderer.AddPasses(_graph, handle, [screen], _scopes, new PageFrame((int)target.Width, (int)target.Height, scale, _frame++, 0, clearColor, damage));
        _graph.Execute();
        return damage is null || renderer.DamageHonoured;
    }

    private static float Linear(byte v)
    {
        var c = v / 255f;
        return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    /// <summary>Reads a texture back as straight RGBA, swapping channels when it is BGRA.</summary>
    public byte[] Read(GpuTexture texture)
    {
        var device = Device ?? throw new InvalidOperationException("There is no GPU device.");
        var bytes = new byte[checked((int)texture.Width * (int)texture.Height * 4)];
        device.ReadTexture(texture, 0, 0, bytes);
        if (texture.Format is GpuFormat.Bgra8Unorm or GpuFormat.Bgra8UnormSrgb)
        {
            for (var i = 0; i + 3 < bytes.Length; i += 4)
            {
                (bytes[i], bytes[i + 2]) = (bytes[i + 2], bytes[i]);
            }
        }

        return bytes;
    }

    /// <summary>Draws the screen into a new offscreen texture of the given size and reads it back.</summary>
    public CapturedFrame CaptureGpu(PageScreen screen, int width, int height, float scale)
    {
        var device = Device ?? throw new InvalidOperationException("There is no GPU device.");
        using var target = device.CreateTexture(new TextureDesc((uint)width, (uint)height, GpuFormat.Rgba8UnormSrgb, TextureUsage.RenderTarget | TextureUsage.CopySource));
        Draw(screen, target, scale);
        return new CapturedFrame(width, height, Read(target), "gpu: " + device.Adapter.Name);
    }

    // Source-over of straight-alpha RGBA onto an opaque page.
    private static void BlendOver(byte[] page, byte[] over)
    {
        for (var i = 0; i + 3 < page.Length && i + 3 < over.Length; i += 4)
        {
            var a = over[i + 3];
            if (a == 0)
            {
                continue;
            }

            for (var c = 0; c < 3; c++)
            {
                page[i + c] = (byte)(((over[i + c] * a) + (page[i + c] * (255 - a)) + 127) / 255);
            }
        }
    }

    /// <summary>Paints the screen's current display list with OneRender's own rasterizer.</summary>
    /// <param name="screen">The laid-out page.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="scale">Device pixels per CSS pixel.</param>
    /// <param name="transparent">Start from a clear surface instead of white, so what the page does not paint keeps alpha 0 (straight alpha in the result).</param>
    public static CapturedFrame Rasterize(PageScreen screen, int width, int height, float scale, bool transparent = false)
    {
        var list = screen.Draw?.List ?? throw new InvalidOperationException("The page has not been laid out yet.");
        var images = screen.Draw?.Images;
        if (images is not null)
        {
            images.RasterScale = scale;
        }

        var (pageWidth, pageHeight) = (screen.Size.Width, screen.Size.Height);
        var inset = screen.OriginX != 0 || screen.OriginY != 0 || width != pageWidth || height != pageHeight;
        var image = DisplayListRasterizer.Render(list, inset ? pageWidth : width, inset ? pageHeight : height, new RasterOptions { DevicePixelRatio = scale, Background = transparent ? new PaintColor(0f, 0f, 0f, 0f) : PaintColor.White, Images = images }, CancellationToken.None);
        if (screen.Overlay is { } highlight)
        {
            // The selection highlight is a second list over the page: drawn on a clear surface, then blended onto the page's pixels.
            var over = DisplayListRasterizer.Render(highlight, inset ? pageWidth : width, inset ? pageHeight : height, new RasterOptions { DevicePixelRatio = scale, Background = new PaintColor(0f, 0f, 0f, 0f) }, CancellationToken.None);
            BlendOver(image.Pixels, over.Pixels);
        }

        if (!inset)
        {
            return Bar(image.Pixels);
        }

        // The page was laid out inside the safe area: it is placed there in a frame the size of the window, filled with the page's canvas colour.
        var canvas = screen.CanvasColor();
        var full = new byte[checked(width * height * 4)];
        for (var i = 0; i < full.Length; i += 4)
        {
            full[i] = canvas.R;
            full[i + 1] = canvas.G;
            full[i + 2] = canvas.B;
            full[i + 3] = transparent ? (byte)0 : (byte)255;
        }

        for (var y = 0; y < pageHeight; y++)
        {
            var dy = y + screen.OriginY;
            if (dy < 0 || dy >= height)
            {
                continue;
            }

            var cols = Math.Min(pageWidth, width - screen.OriginX);
            if (cols > 0 && screen.OriginX >= 0)
            {
                Buffer.BlockCopy(image.Pixels, y * pageWidth * 4, full, ((dy * width) + screen.OriginX) * 4, cols * 4);
            }
        }

        return Bar(full);

        CapturedFrame Bar(byte[] pixels)
        {
            if (screen.Bar?.Draw is { } bar)
            {
                // The find bar is a page of its own in window pixels, drawn on a clear surface and blended over the page.
                if (bar.Images is { } barImages)
                {
                    barImages.RasterScale = scale;
                }

                var over = DisplayListRasterizer.Render(bar.List, width, height, new RasterOptions { DevicePixelRatio = scale, Background = new PaintColor(0f, 0f, 0f, 0f), Images = bar.Images }, CancellationToken.None);
                BlendOver(pixels, over.Pixels);
            }

            return new CapturedFrame(width, height, pixels, "rasterizer");
        }
    }

    /// <summary>
    /// Redraws one region of a frame <see cref="Rasterize"/> made earlier, in place. Only for a page with no inset, no highlight and no bar over it
    /// (<see cref="PageScreen.TakePaintRegions(List{RectI})"/> says so) and an opaque window.
    /// </summary>
    public static void RasterizeRegion(PageScreen screen, RgbaImage surface, RectI region, float scale)
    {
        var list = screen.Draw?.List ?? throw new InvalidOperationException("The page has not been laid out yet.");
        var images = screen.Draw?.Images;
        if (images is not null)
        {
            images.RasterScale = scale;
        }

        DisplayListRasterizer.RenderRegion(list, surface, region, new RasterOptions { DevicePixelRatio = scale, Background = PaintColor.White, Images = images }, CancellationToken.None);
    }

    /// <summary>
    /// Redraws the regions of a kept frame and brings the window-order copy of the same pixels up to date for them. The rectangles it returns are
    /// the ones that changed, for <c>Window.PresentPixels</c>. Only for an opaque window and a page that allows partial drawing
    /// (<see cref="PageScreen.TakePaintRegions(List{RectI})"/> says so).
    /// </summary>
    /// <param name="screen">The page.</param>
    /// <param name="surface">The kept frame, straight RGBA, updated in place.</param>
    /// <param name="bgra">The same frame in blue, green, red order, updated for the regions.</param>
    /// <param name="regions">What to redraw, in window pixels.</param>
    /// <param name="scale">Device pixels per CSS pixel.</param>
    /// <param name="dirty">Receives the rectangles that changed; at least as long as <paramref name="regions"/>.</param>
    /// <returns>How many rectangles were written to <paramref name="dirty"/>.</returns>
    internal static int PaintRegions(PageScreen screen, RgbaImage surface, byte[] bgra, IReadOnlyList<RectI> regions, float scale, Span<PixelRect> dirty) =>
        PaintRegions(screen, surface, bgra, regions, default, scale, dirty);

    /// <summary>
    /// As the overload without a copy, after first moving the pixels of <paramref name="copy"/> inside both copies of the frame (what a scroll
    /// leaves). The areas are then drawn without the moved part, so a scroll costs the strip that came into view and the window system is told
    /// about the moved rectangle and the areas.
    /// </summary>
    /// <param name="screen">The page.</param>
    /// <param name="surface">The kept frame, straight RGBA, updated in place.</param>
    /// <param name="bgra">The same frame in blue, green, red order.</param>
    /// <param name="regions">What to redraw, in window pixels.</param>
    /// <param name="scale">Device pixels per CSS pixel.</param>
    /// <param name="dirty">Receives the rectangles that changed; one longer than <paramref name="regions"/> can need.</param>
    /// <param name="copy">The move to make first, or <c>default</c> for none.</param>
    internal static int PaintRegions(PageScreen screen, RgbaImage surface, byte[] bgra, IReadOnlyList<RectI> regions, PixelCopy copy, float scale, Span<PixelRect> dirty)
    {
        var count = 0;
        var copied = copy.Area;
        if (!copy.IsEmpty)
        {
            MovePixels(surface.Pixels, surface.Width, copied, copy.Dx, copy.Dy);
            MovePixels(bgra, surface.Width, copied, copy.Dx, copy.Dy);
            dirty[count++] = new PixelRect(copied.X, copied.Y, copied.Width, copied.Height);
        }

        Span<RectI> strips = stackalloc RectI[4];
        for (var i = 0; i < regions.Count && count < dirty.Length; i++)
        {
            var region = regions[i];
            if (region.Width <= 0 || region.Height <= 0)
            {
                continue;
            }

            if (copy.IsEmpty || i >= copy.WholeFrom || !Overlaps(region, copied))
            {
                DrawArea(screen, surface, bgra, region, scale);
            }
            else
            {
                // What the copy did not cover: the strips of the area around the copied part.
                var cx0 = Math.Max(region.X, copied.X);
                var cy0 = Math.Max(region.Y, copied.Y);
                var cx1 = Math.Min(region.Right, copied.Right);
                var cy1 = Math.Min(region.Bottom, copied.Bottom);
                strips[0] = new RectI(region.X, region.Y, region.Width, cy0 - region.Y);
                strips[1] = new RectI(region.X, cy1, region.Width, region.Bottom - cy1);
                strips[2] = new RectI(region.X, cy0, cx0 - region.X, cy1 - cy0);
                strips[3] = new RectI(cx1, cy0, region.Right - cx1, cy1 - cy0);
                foreach (var strip in strips)
                {
                    if (strip.Width > 0 && strip.Height > 0)
                    {
                        DrawArea(screen, surface, bgra, strip, scale);
                    }
                }
            }

            dirty[count++] = new PixelRect(region.X, region.Y, region.Width, region.Height);
        }

        return count;
    }

    private static void DrawArea(PageScreen screen, RgbaImage surface, byte[] bgra, RectI area, float scale)
    {
        RasterizeRegion(screen, surface, area, scale);
        ToWindowPixels(surface.Pixels, bgra, surface.Width, surface.Height, area, transparent: false);
    }

    private static bool Overlaps(in RectI a, in RectI b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    // Copies the rows of the destination from where they were, (dx, dy) away, in an order that never reads a row already written.
    private static void MovePixels(byte[] px, int width, RectI dst, int dx, int dy)
    {
        int stride = width * 4, bytes = dst.Width * 4;
        if (dy > 0)
        {
            for (var y = dst.Bottom - 1; y >= dst.Y; y--)
            {
                Array.Copy(px, ((y - dy) * stride) + ((dst.X - dx) * 4), px, (y * stride) + (dst.X * 4), bytes);
            }
        }
        else
        {
            for (var y = dst.Y; y < dst.Bottom; y++)
            {
                Array.Copy(px, ((y - dy) * stride) + ((dst.X - dx) * 4), px, (y * stride) + (dst.X * 4), bytes);
            }
        }
    }

    // The window takes blue, green, red order; a see-through window takes premultiplied colour (the rasterizer's is straight), an opaque one ignores alpha.
    internal static void ToWindowPixels(byte[] rgba, byte[] bgra, int w, int h, RectI area, bool transparent)
    {
        var x0 = Math.Clamp(area.X, 0, w);
        var y0 = Math.Clamp(area.Y, 0, h);
        var x1 = Math.Clamp(area.Right, 0, w);
        var y1 = Math.Clamp(area.Bottom, 0, h);
        for (var y = y0; y < y1; y++)
        {
            var i = ((y * w) + x0) * 4;
            var n = x1 - x0;
            if (!transparent)
            {
                SwapRedBlueOpaque(rgba.AsSpan(i, n * 4), bgra.AsSpan(i, n * 4));
                continue;
            }

            for (var x = x0; x < x1; x++, i += 4)
            {
                var a = rgba[i + 3];
                bgra[i] = (byte)((rgba[i + 2] * a + 127) / 255);
                bgra[i + 1] = (byte)((rgba[i + 1] * a + 127) / 255);
                bgra[i + 2] = (byte)((rgba[i] * a + 127) / 255);
                bgra[i + 3] = a;
            }
        }
    }

    // RGBA to BGRA with alpha forced opaque, four pixels per step where the hardware has a byte shuffle.
    private static void SwapRedBlueOpaque(ReadOnlySpan<byte> src, Span<byte> dst)
    {
        var i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var order = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
            var opaque = Vector128.Create((byte)0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255);
            var keep = Vector128.Create((byte)255, 255, 255, 0, 255, 255, 255, 0, 255, 255, 255, 0, 255, 255, 255, 0);
            for (; i + 16 <= src.Length; i += 16)
            {
                var v = Vector128.Shuffle(Vector128.Create(src.Slice(i, 16)), order);
                ((v & keep) | opaque).CopyTo(dst.Slice(i, 16));
            }
        }

        for (; i < src.Length; i += 4)
        {
            dst[i] = src[i + 2];
            dst[i + 1] = src[i + 1];
            dst[i + 2] = src[i];
            dst[i + 3] = 255;
        }
    }

    public void Dispose()
    {
        Images.Loader.Dispose();
        _graph?.Dispose();
        foreach (var renderer in _renderers.Values)
        {
            renderer.Dispose();
        }

        Device?.WaitIdleUnlessLost();
    }
}

/// <summary>Pixels of a kept frame that moved by whole device pixels (a scroll): the area they end up in, and how far they travelled.</summary>
/// <param name="Area">The destination in frame pixels, cut to the part whose source is inside the frame.</param>
/// <param name="Dx">Horizontal travel; the source is <c>Dx</c> pixels to the left of the destination.</param>
/// <param name="Dy">Vertical travel; the source is <c>Dy</c> pixels above the destination.</param>
internal readonly record struct PixelCopy(RectI Area, int Dx, int Dy)
{
    /// <summary>The index of the first region that is drawn whole after the copy (changes that came after the scroll); the ones before it are drawn without the copied part.</summary>
    public int WholeFrom { get; init; } = int.MaxValue;

    /// <summary>True when there is nothing to copy.</summary>
    public bool IsEmpty => Area.Width <= 0 || Area.Height <= 0;
}
