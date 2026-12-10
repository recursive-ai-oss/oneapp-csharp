using OneRender.Image;
using OneRender.Painting;

namespace OneApp.Rendering;

/// <summary>What <see cref="PageImages"/> knows about one image address.</summary>
internal sealed record PageImageEntry(string ArtId, bool IsSvg, int Width, int Height);

/// <summary>
/// The images a page can show. Pages name images by address (<c>&lt;img src="coin.png"&gt;</c>, <c>background-image: url(coin.png)</c>); the app registers
/// the bytes under that address and the images live in the app's <see cref="ArtAtlas"/> next to the UI's art. OneRender never sees pixels, only the
/// handle and size this class hands back.
/// </summary>
internal sealed partial class PageImages : IImageSource, IImageResolver
{
    /// <summary>The most images one set holds.</summary>
    public const int MaxImages = 4096;

    private readonly ArtAtlas _art;
    private readonly Dictionary<string, int> _handles = new(StringComparer.Ordinal);
    private readonly List<PageImageEntry> _entries = [];
    private readonly List<string> _addresses = [];
    private readonly Dictionary<int, RgbaImage?> _decoded = [];
    private float _rasterScale = 1f;
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);

    /// <summary>Creates an empty set over the app's art atlas.</summary>
    /// <param name="art">The atlas the images are registered in.</param>
    public PageImages(ArtAtlas art)
    {
        ArgumentNullException.ThrowIfNull(art);
        _art = art;
        Loader = new PageImageLoader(this);
    }

    /// <summary>Loads the pictures pages name by <c>file:</c>, <c>http:</c> and <c>https:</c> address into this set.</summary>
    internal PageImageLoader Loader { get; }

    /// <summary>How many addresses are registered.</summary>
    public int Count => _entries.Count;

    /// <summary>Registers an image or SVG file under an address.</summary>
    /// <param name="address">The address as the page writes it.</param>
    /// <param name="data">The file's bytes (PNG, JPEG, WebP, SVG...).</param>
    /// <returns>The handle pages use for it.</returns>
    /// <exception cref="AtlasAssetException">The file is damaged, too large, or the set is full.</exception>
    public ImageHandle Add(string address, ReadOnlyMemory<byte> data)
    {
        ArgumentException.ThrowIfNullOrEmpty(address);
        if (_handles.TryGetValue(address, out var existing))
        {
            Replace(address, data);
            return new ImageHandle(existing);
        }

        if (_entries.Count >= MaxImages)
        {
            throw new AtlasAssetException($"A page image set holds at most {MaxImages} images.");
        }

        var handle = _entries.Count + 1;
        _entries.Add(Register("page-img:" + handle, data));
        _addresses.Add(address);
        _handles[address] = handle;
        TryAnimate(handle, data);
        return new ImageHandle(handle);
    }

    /// <summary>
    /// Replaces the pixels behind an address. Pages that show it draw the new pixels from the next frame when the size is unchanged
    /// (call <c>PageSet.InvalidateImage</c>); a new size needs the page to lay out again.
    /// </summary>
    /// <param name="address">A registered address.</param>
    /// <param name="data">The new file.</param>
    /// <returns>The image's handle.</returns>
    /// <exception cref="KeyNotFoundException">The address is not registered.</exception>
    /// <exception cref="AtlasAssetException">The file is damaged or too large.</exception>
    public ImageHandle Replace(string address, ReadOnlyMemory<byte> data)
    {
        if (!_handles.TryGetValue(address, out var handle))
        {
            throw new KeyNotFoundException($"No image is registered under '{address}'.");
        }

        DropAnimation(handle);
        _entries[handle - 1] = Register("page-img:" + handle, data);
        _decoded.Remove(handle);
        TryAnimate(handle, data);
        return new ImageHandle(handle);
    }

    private readonly Dictionary<(object Owner, int Handle), ImageHandle> _mirrors = [];

    /// <summary>
    /// Registers, or replaces, the pixels a host image source holds behind one of its handles. The pixels go through the atlas as a PNG, so the same
    /// entry serves the GPU and the rasterizer.
    /// </summary>
    /// <param name="owner">The source's window-local wrapper; handles of different sources do not clash.</param>
    /// <param name="outside">The source's handle.</param>
    /// <param name="pixels">The current pixels.</param>
    /// <returns>The handle the display list uses.</returns>
    /// <exception cref="AtlasAssetException">The set is full or the bitmap is too large.</exception>
    internal ImageHandle SetMirror(object owner, ImageHandle outside, RgbaImage pixels)
    {
        var png = new CapturedFrame(pixels.Width, pixels.Height, pixels.Pixels, "image").ToPng();
        if (_mirrors.TryGetValue((owner, outside.Value), out var known))
        {
            _entries[known.Value - 1] = Register("page-img:" + known.Value, png);
            _decoded.Remove(known.Value);
            return known;
        }

        if (_entries.Count >= MaxImages)
        {
            throw new AtlasAssetException($"A page image set holds at most {MaxImages} images.");
        }

        var handle = _entries.Count + 1;
        _entries.Add(Register("page-img:" + handle, png));
        _addresses.Add("host-image:" + handle);
        return _mirrors[(owner, outside.Value)] = new ImageHandle(handle);
    }

    /// <summary>
    /// Registers, or replaces, a picture that changes often (a video's current frame) from straight-alpha RGBA pixels, without encoding them. The same
    /// <paramref name="key"/> keeps the same handle.
    /// </summary>
    /// <param name="owner">Who owns the key; keys of different owners do not clash.</param>
    /// <param name="key">The caller's name for the picture.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="pixels">Exactly <c>width * height * 4</c> bytes; the atlas keeps the array, so the caller must not change it afterwards.</param>
    /// <returns>The handle the display list uses.</returns>
    /// <exception cref="AtlasAssetException">The set is full or the bitmap is too large.</exception>
    internal ImageHandle SetPixels(object owner, int key, int width, int height, byte[] pixels)
    {
        if (_mirrors.TryGetValue((owner, key), out var known))
        {
            var id = _entries[known.Value - 1].ArtId;
            _art.AddPixels(id, width, height, pixels);
            _entries[known.Value - 1] = new PageImageEntry(id, false, width, height);
            _decoded.Remove(known.Value);
            return known;
        }

        if (_entries.Count >= MaxImages)
        {
            throw new AtlasAssetException($"A page image set holds at most {MaxImages} images.");
        }

        var handle = _entries.Count + 1;
        var artId = "page-img:" + handle;
        _art.AddPixels(artId, width, height, pixels);
        _entries.Add(new PageImageEntry(artId, false, width, height));
        _addresses.Add("host-image:" + handle);
        return _mirrors[(owner, key)] = new ImageHandle(handle);
    }

    /// <summary>The handle of an address, if it is registered.</summary>
    /// <param name="address">The address.</param>
    /// <param name="handle">The handle.</param>
    /// <returns>True when registered.</returns>
    public bool TryGetHandle(string address, out ImageHandle handle)
    {
        if (_handles.TryGetValue(address, out var h))
        {
            handle = new ImageHandle(h);
            return true;
        }

        handle = default;
        return false;
    }

    /// <inheritdoc />
    public bool TryGetImage(string address, out ImageInfo image) => TryGetImage(address, null, out image);

    /// <summary>The image at an address as one window shows it: an animated picture answers with the frame that window is on.</summary>
    internal bool TryGetImage(string address, AnimationView? view, out ImageInfo image)
    {
        // A data: URL carries its own bytes: register it the first time a page asks, so <img src="data:..."> and url(data:...) draw without the app
        // having to know about them. A URL that does not decode (or is not an image) is remembered as failed and not tried again.
        if (DataUri.IsDataUri(address) && !_handles.ContainsKey(address) && !_failed.Contains(address))
        {
            try
            {
                if (DataUri.TryDecode(address, out var bytes) && _entries.Count < MaxImages)
                {
                    Add(address, bytes);
                }
                else
                {
                    _failed.Add(address);
                }
            }
            catch (AtlasAssetException)
            {
                _failed.Add(address);
            }
        }

        if (address is not null && _handles.TryGetValue(address, out var h))
        {
            var e = _entries[h - 1];
            image = new ImageInfo(new ImageHandle(h), e.Width, e.Height);
            if (_animations.TryGetValue(h, out var animation))
            {
                if (view is not null)
                {
                    image = image with { Handle = view.Show(animation) };
                }
                else
                {
                    // Nobody tracks a clock here (a print, an export): the first frame, as a still picture.
                    Ensure(animation, 0);
                }
            }

            return true;
        }

        image = default;
        return false;
    }

    /// <summary>
    /// What the CPU rasterizer draws SVG images at, in pixels per natural pixel. Set before rasterizing; a change drops the decoded SVGs.
    /// </summary>
    internal float RasterScale
    {
        get => _rasterScale;
        set
        {
            if (value != _rasterScale)
            {
                _rasterScale = value;
                _decoded.Clear();
            }
        }
    }

    /// <inheritdoc />
    public RgbaImage? Resolve(ImageHandle handle)
    {
        if (_decoded.TryGetValue(handle.Value, out var cached))
        {
            return cached;
        }

        RgbaImage? image = null;
        if (Entry(handle) is { } entry && _art.TryDecode(entry.ArtId, _rasterScale, out var w, out var h, out var px))
        {
            image = new RgbaImage(w, h, px);
        }

        _decoded[handle.Value] = image;
        return image;
    }

    internal PageImageEntry? Entry(ImageHandle handle) =>
        (uint)(handle.Value - 1) < (uint)_entries.Count ? _entries[handle.Value - 1] : null;

    internal string? AddressOf(ImageHandle handle) =>
        (uint)(handle.Value - 1) < (uint)_addresses.Count ? _addresses[handle.Value - 1] : null;

    private PageImageEntry Register(string id, ReadOnlyMemory<byte> data)
    {
        var svg = LooksLikeSvg(data.Span);
        if (svg)
        {
            _art.AddSvg(id, data);
        }
        else
        {
            _art.AddImage(id, data);
        }

        _art.TryGetNaturalSize(id, out var w, out var h);
        return new PageImageEntry(id, svg, w, h);
    }

    private static bool LooksLikeSvg(ReadOnlySpan<byte> data)
    {
        // An SVG is text that holds an <svg element near the start; every raster format starts with binary magic.
        var n = Math.Min(data.Length, 1024);
        return data[..n].IndexOf("<svg"u8) >= 0;
    }
}
