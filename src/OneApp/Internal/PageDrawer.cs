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

    public PageDrawer(GpuDevice? device, IReadOnlyList<byte[]> extraFonts)
    {
        Device = device;
        Library = new FontLibrary();
        Fonts = new PageFonts(Library);
        foreach (var face in DefaultFonts.Faces)
        {
            Fonts.Add(face.ReadAllBytes(), face.Family);
        }

        foreach (var font in extraFonts)
        {
            Fonts.Add(font);
        }

        // Last, so they only supply characters no family the page names has (key symbols, arrows, scripts the app's packages add).
        Fonts.AddFallbackFaces();

        Glyphs = new GlyphAtlas(Library);
        Art = new ArtAtlas();
        Images = new PageImages(Art);
    }

    public GpuDevice? Device { get; }

    public FontLibrary Library { get; }

    public PageFonts Fonts { get; }

    public GlyphAtlas Glyphs { get; }

    public ArtAtlas Art { get; }

    public PageImages Images { get; }

    /// <summary>Frames drawn on the GPU so far.</summary>
    public int GpuFrames => _frame - 1;

    public PageScreen CreateScreen(string html, Action<InteractivePage>? setup, ScrollbarMode scrollbars = ScrollbarMode.Classic, StylesheetSource? sheets = null, IImageSource? imageSource = null, bool wrapTab = true) =>
        PageScreen.FromHtml(html, new PageOptions(Fonts)
        {
            Images = Images,
            Scrollbars = scrollbars,
            WrapTabNavigation = wrapTab,
            BaseUrl = sheets?.BaseUrl,
            StylesheetBytes = sheets?.Bytes,
            ImageSource = imageSource,
            Setup = setup is null ? null : s => setup(s.Interactive!),
        });

    public PageScreen CreateScreen(OneApp.Components.ComponentHost components, Action<InteractivePage>? setup, ScrollbarMode scrollbars = ScrollbarMode.Classic, StylesheetSource? sheets = null, IImageSource? imageSource = null, bool wrapTab = true) =>
        PageScreen.FromComponents(components, new PageOptions(Fonts)
        {
            Images = Images,
            Scrollbars = scrollbars,
            WrapTabNavigation = wrapTab,
            BaseUrl = sheets?.BaseUrl,
            StylesheetBytes = sheets?.Bytes,
            ImageSource = imageSource,
            Setup = setup is null ? null : s => setup(s.Interactive!),
        });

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
        renderer.AddPasses(_graph, handle, [screen], _scopes, new PageFrame((int)target.Width, (int)target.Height, scale, _frame++, 0, Vector4.One));
        _graph.Execute();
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

    /// <summary>Paints the screen's current display list with OneRender's own rasterizer.</summary>
    public static CapturedFrame Rasterize(PageScreen screen, int width, int height, float scale)
    {
        var list = screen.Draw?.List ?? throw new InvalidOperationException("The page has not been laid out yet.");
        var images = screen.Draw?.Images;
        if (images is not null)
        {
            images.RasterScale = scale;
        }

        var image = DisplayListRasterizer.Render(list, width, height, new RasterOptions { DevicePixelRatio = scale, Background = PaintColor.White, Images = images }, CancellationToken.None);
        return new CapturedFrame(width, height, image.Pixels, "rasterizer");
    }

    public void Dispose()
    {
        _graph?.Dispose();
        foreach (var renderer in _renderers.Values)
        {
            renderer.Dispose();
        }

        Device?.WaitIdleUnlessLost();
    }
}
