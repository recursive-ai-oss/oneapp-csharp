using System.Numerics;
using OneApp.Rendering;
using OneRender.Fonts;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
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

    /// <summary>Draws the screen onto a render-target texture over white, in the texture's own size.</summary>
    public void Draw(PageScreen screen, GpuTexture target, float scale)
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
        renderer.AddPasses(_graph, handle, [screen], _scopes, new PageFrame((int)target.Width, (int)target.Height, scale, _frame++, 0, clearColor));
        _graph.Execute();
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
    /// (<see cref="PageScreen.TakePaintRegion"/> says so) and an opaque window.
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
