using OneRender;
using OneRender.Painting;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

/// <summary>
/// The image source one window's page asks. Addresses a page writes are resolved the way a browser resolves them: against the document's base address
/// (the window's base, then a <c>&lt;base href&gt;</c> in the page), and the picture is loaded from there (<c>file:</c> from disk, <c>http:</c> and
/// <c>https:</c> in the background) into the app's image set. What the app or the host registered under the address as written still wins. For each
/// <c>img</c> it also picks the picture from <c>srcset</c>, <c>sizes</c> and <c>picture</c>, and remembers which element asked for which address, so the
/// screen can fire <c>load</c> and <c>error</c> at it.
/// </summary>
internal sealed class BaseImageSource(IImageSource inner, PageImages own, PageImageLoader loader, Func<string?> documentBase, Func<(double Width, double Height, double Density)> viewport) : IImageSource
{
    // A picture chosen for a density other than 1 carries it after this mark, so the size reported for it is the density-corrected one (HTML, "density-corrected natural size").
    private const char DensityMark = '\u0001';

    private readonly Dictionary<string, string> _absolute = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Address, double Density)> _marked = new(StringComparer.Ordinal);
    private readonly List<(Node Element, string Address)> _scan = [];
    private string? _baseSeen;
    private readonly PageImages.AnimationView _animations = own.CreateView();

    /// <summary>The image source underneath: the app's set, then the host's.</summary>
    public IImageSource Inner => inner;

    /// <inheritdoc />
    public bool TryGetImage(string address, out ImageInfo image) => TryGetImage(address, false, out image);

    /// <inheritdoc />
    public bool TryGetImage(string address, bool storedOrientation, out ImageInfo image)
    {
        image = default;
        if (string.IsNullOrEmpty(address))
        {
            return false;
        }

        var density = 1.0;
        if (address.Contains(DensityMark, StringComparison.Ordinal))
        {
            if (!_marked.TryGetValue(address, out var split))
            {
                var at = address.IndexOf(DensityMark, StringComparison.Ordinal);
                split = (address[..at], double.TryParse(address.AsSpan(at + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && d > 0 ? d : 1);
                _marked[address] = split;
            }

            (address, density) = split;
        }

        if (!Find(address, storedOrientation, out image))
        {
            return false;
        }

        if (density != 1)
        {
            image = image with { Width = image.Width / density, Height = image.Height / density };
        }

        return true;
    }

    /// <inheritdoc />
    public bool AdvanceAnimatedImages(double nowMs, bool paused, out double nextMs) => _animations.Advance(nowMs, paused, out nextMs);

    /// <inheritdoc />
    public void NoteImageVisibility(ReadOnlySpan<int> drawn, ReadOnlySpan<int> inView) => _animations.NoteVisibility(drawn, inView);

    /// <inheritdoc />
    public bool TryGetImageRatio(string address, out double ratio) => inner.TryGetImageRatio(address, out ratio);

    /// <inheritdoc />
    public bool TryGetCanvas(Node element, out ImageInfo image) => inner.TryGetCanvas(element, out image);

    /// <inheritdoc />
    public bool TryGetElementSource(Node element, out string address)
    {
        if (inner.TryGetElementSource(element, out address))
        {
            _scan.Add((element, address));
            return true;
        }

        address = string.Empty;
        if (element.LocalName != "img")
        {
            return false;
        }

        var (width, height, density) = viewport();
        var candidates = new ImageCandidates(element.GetAttribute("src"), element.GetAttribute("srcset"), element.GetAttribute("sizes"), Sources(element));
        if (ImageSelection.Choose(candidates, width, height, density) is not { } chosen)
        {
            return false;
        }

        address = chosen.Density == 1 ? chosen.Url : chosen.Url + DensityMark + chosen.Density.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        _scan.Add((element, address));
        return true;
    }

    /// <summary>Where the picture at an address stands, starting to load it when it is the first ask.</summary>
    public ImageStatus Status(string address)
    {
        var at = address.IndexOf(DensityMark, StringComparison.Ordinal);
        if (at >= 0)
        {
            address = address[..at];
        }

        if (Find(address, false, out _))
        {
            return ImageStatus.Loaded;
        }

        return string.IsNullOrEmpty(address) ? ImageStatus.Failed : Failure(address);
    }

    /// <summary>The elements that asked for a picture since the last call, with the address each was given.</summary>
    public List<(Node Element, string Address)> TakeScan()
    {
        var taken = new List<(Node, string)>(_scan);
        _scan.Clear();
        return taken;
    }

    /// <summary>Whether elements asked since the last <see cref="TakeScan"/>.</summary>
    public bool HasScan => _scan.Count > 0;

    private ImageStatus Failure(string address)
    {
        var absolute = Absolute(address);
        return loader.Request(absolute) == ImageStatus.Pending ? ImageStatus.Pending : ImageStatus.Failed;
    }

    private bool Find(string address, bool storedOrientation, out ImageInfo image)
    {
        if (Own(address, storedOrientation, out image))
        {
            return true;
        }

        var absolute = Absolute(address);
        if (!ReferenceEquals(absolute, address) && !string.Equals(absolute, address, StringComparison.Ordinal) && Own(absolute, storedOrientation, out image))
        {
            return true;
        }

        if (loader.Request(absolute) == ImageStatus.Loaded)
        {
            return own.TryGetImage(absolute, _animations, out image);
        }

        image = default;
        return false;
    }

    // The app's set answers with this window's frame of an animated picture; anything else chained behind it answers as it always did.
    private bool Own(string address, bool storedOrientation, out ImageInfo image) =>
        inner is WindowImages window ? window.TryGetImage(address, storedOrientation, _animations, out image)
        : ReferenceEquals(inner, own) ? own.TryGetImage(address, _animations, out image)
        : inner.TryGetImage(address, storedOrientation, out image);

    private string Absolute(string address)
    {
        var current = documentBase();
        if (!string.Equals(current, _baseSeen, StringComparison.Ordinal))
        {
            // The base changed (a <base href> appeared, or the page was replaced): earlier answers were for the old one.
            _absolute.Clear();
            _baseSeen = current;
        }

        if (!_absolute.TryGetValue(address, out var absolute))
        {
            absolute = ResourceAddress.Resolve(current, address.Trim());
            _absolute[address] = absolute;
        }

        return absolute;
    }

    private static List<PictureSource>? Sources(Node img)
    {
        var parent = img.Parent;
        if (parent.IsNull || parent.LocalName != "picture")
        {
            return null;
        }

        List<PictureSource>? list = null;
        for (var n = parent.FirstChild; !n.IsNull && n != img; n = n.NextSibling)
        {
            if (n.Kind == NodeKind.Element && n.LocalName == "source")
            {
                (list ??= []).Add(new PictureSource(n.GetAttribute("type"), n.GetAttribute("media"), n.GetAttribute("srcset"), n.GetAttribute("sizes")));
            }
        }

        return list;
    }
}
