using OneApp.Components;
using OneRender;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Text;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Rendering;

/// <summary>What a page is made from.</summary>
internal sealed class PageOptions
{
    /// <summary>Creates options.</summary>
    /// <param name="fonts">The fonts the page may use.</param>
    public PageOptions(PageFonts fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        Fonts = fonts;
    }

    /// <summary>The fonts the page may use.</summary>
    public PageFonts Fonts { get; }

    /// <summary>The images the page can name; none when <see langword="null"/>.</summary>
    public PageImages? Images { get; init; }

    /// <summary>A host's image source, asked after <see cref="Images"/>; see <see cref="AppOptions.ImageSource"/>. Null for none.</summary>
    public IImageSource? ImageSource { get; init; }

    /// <summary>The address the page is deemed to have; relative <c>href</c>s of linked style sheets resolve against it. Null for none.</summary>
    public string? BaseUrl { get; init; }

    /// <summary>Plays the page's media elements; null for none.</summary>
    public IMediaHost? Media { get; init; }

    /// <summary>The app's rule for the documents <c>iframe</c>, <c>object</c> and <c>embed</c> ask for; null is the built-in rule.</summary>
    public Func<DocumentRequest, DocumentAnswer>? Documents { get; init; }

    /// <summary>Turns documents that are not HTML into HTML for those elements; null for none.</summary>
    public IReadOnlyList<IDocumentConverter>? DocumentConverters { get; init; }

    /// <summary>Returns the bytes of a linked or imported style sheet for an absolute address, or null when there is none. Null means no sheet can be loaded.</summary>
    public Func<string, byte[]?>? StylesheetBytes { get; init; }

    /// <summary>
    /// Whether scroll containers and the document get classic scrollbars with their space (<see cref="ScrollbarMode.Classic"/>, the default), as Chrome
    /// lays out a page with classic scrollbars, or none (<see cref="ScrollbarMode.Hidden"/>).
    /// </summary>
    public ScrollbarMode Scrollbars { get; init; } = ScrollbarMode.Classic;

    /// <summary>The look of unstyled form controls (HTML Standard §15.5).</summary>
    public OneRender.Forms.FormTheme FormTheme { get; init; }

    /// <summary>Whether Tab past the last focusable element goes to the first (and Shift+Tab past the first to the last). Default true: an app window has no browser chrome to move focus to.</summary>
    public bool WrapTabNavigation { get; init; } = true;

    /// <summary>How long the page stays unchanged before it trims its memory, and whether a hidden page trims at once; zero turns both off. Default: off, for pages an app builds itself.</summary>
    public TimeSpan IdleTrim { get; init; }

    /// <summary>
    /// Runs when the page is created: once at the start, and again after <see cref="PageScreen.Refresh"/>. A size or scale change resizes the
    /// page in place, so listeners, focus, typed values and scroll positions stay. Register DOM listeners here: <c>s.Interactive!.Events.AddEventListener(...)</c>.
    /// </summary>
    public Action<PageScreen>? Setup { get; init; }
}

/// <summary>
/// One OneRender page shown as a screen: an HTML document (<see cref="Interactive"/>) or a builder tree (<see cref="Live"/>). It lays out at the size of the
/// window in CSS px, keeps its display list up to date, takes input and time, and offers lookups by name for the harness.
/// </summary>
/// <example>
/// Show an HTML page from a screen builder, with a handler that sends a command:
/// <code>
/// var fonts = new PageFonts(app.Fonts);
/// fonts.Add(File.ReadAllBytes("fonts/Body.ttf"), "Body");
/// app.Pages.Show("menu", PageScreen.FromHtml("&lt;button id=\"start\"&gt;Start&lt;/button&gt;", new PageOptions(fonts)
/// {
///     Setup = s =&gt; s.Interactive!.Events.AddEventListener(
///         EventTarget.Of(s.Interactive.FindElement("start")), "click", _ =&gt; Meter.Of(app.World).Send.Add(1)),
/// }));
/// </code>
/// </example>
internal sealed partial class PageScreen
{
    private readonly string? _html;
    private readonly StyledTree? _tree;
    private readonly ComponentHost? _components;
    private readonly PageOptions _options;
    private readonly Painter _painter = new();
    private readonly RetainedDisplayList _list = new();
    private double _now;
    private MouseButtons _buttonsDown;
    private int _width;
    private int _height;
    private float _scale;
    private PaintOptions _paint;
    private int _generation = -1;
    private bool _changed = true;
    private WindowImages? _windowImages;

    private PageScreen(string? html, StyledTree? tree, PageOptions options, ComponentHost? components = null)
    {
        _html = html;
        _tree = tree;
        _options = options;
        _components = components;
    }

    /// <summary>A screen that shows a OneUI component tree: the page follows the components' document and takes their commits as they come.</summary>
    /// <param name="components">The host that applies the components' commits.</param>
    /// <param name="options">Fonts, images and setup.</param>
    internal static PageScreen FromComponents(ComponentHost components, PageOptions options)
    {
        ArgumentNullException.ThrowIfNull(components);
        ArgumentNullException.ThrowIfNull(options);
        var screen = new PageScreen(null, null, options, components);
        components.Changed += () => screen._changed = true;
        return screen;
    }

    /// <summary>The component host of a component screen; null for the others.</summary>
    internal ComponentHost? Components => _components;

    /// <summary>A screen from HTML and CSS (inline <c>&lt;style&gt;</c> and style attributes).</summary>
    /// <param name="html">The document.</param>
    /// <param name="options">Fonts, images and setup.</param>
    public static PageScreen FromHtml(string html, PageOptions options)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(options);
        return new PageScreen(html, null, options);
    }

    /// <summary>A screen from a builder tree. The tree stays the caller's to edit; changes show on the next frame.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="options">Fonts, images and setup.</param>
    public static PageScreen FromTree(StyledTree tree, PageOptions options)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(options);
        return new PageScreen(null, tree, options);
    }

    /// <summary>A screen that draws a display list built by hand (tests, tools). It lays out nothing and takes no input.</summary>
    internal static PageScreen FromList(DisplayList list, PageImages? images)
    {
        var screen = new PageScreen(null, null, new PageOptions(new PageFonts(new OneApp.Rendering.FontLibrary())) { Images = images });
        screen.Draw = new PageDraw(list, images);
        screen._width = int.MaxValue;
        screen._height = int.MaxValue;
        screen._scale = 1f;
        return screen;
    }

    /// <summary>The name the screen was shown under.</summary>
    public string Name { get; internal set; } = "";

    /// <summary>Drawn when true (the default) and takes input.</summary>
    public bool Visible { get; set; } = true;

    /// <summary>Screens draw in ascending order; later ones are on top.</summary>
    public int Order { get; set; }

    /// <summary>The interactive page of an HTML screen; null for a builder screen or before the first frame.</summary>
    public InteractivePage? Interactive { get; private set; }

    /// <summary>The live page of a builder screen; null for an HTML screen or before the first frame.</summary>
    public LivePage? Live { get; private set; }

    /// <summary>How many times the page was created (the first frame, then once per size or scale change).</summary>
    public int Creations { get; private set; }

    /// <summary>The viewport in CSS px.</summary>
    public (double Width, double Height) Viewport => _scale > 0 ? (_width / _scale, _height / _scale) : default;

    internal PageDraw? Draw { get; private set; }

    /// <summary>True when something that shows changed since the last call, then false until the next change.</summary>
    // What the page asks for images: the app's set, with the host's source chained after it when there is one.
    private IImageSource? PageImageSource =>
        WrapImages(_options.Images is { } own && _options.ImageSource is { } host ? _windowImages ??= new WindowImages(own, host) : _options.Images);

    /// <summary>The options the screen was made with (fonts, images, base address, style sheet lookup).</summary>
    internal PageOptions Options => _options;

    /// <summary>The image source the page draws from: the app's set, then the host's.</summary>
    internal IImageSource? ImageSource => PageImageSource;

    /// <summary>Whether the page's image source can supply the picture at this address (registered, a decodable data: URL, or the host's).</summary>
    internal bool HasImage(string address) => ImageStatus(address) == Rendering.ImageStatus.Loaded;

    /// <summary>
    /// The pixels behind a handle of the host image source changed and kept their size: takes them again and repaints what shows them.
    /// </summary>
    internal void InvalidateImage(ImageHandle outside)
    {
        if (_windowImages is not { } images || !images.Refresh(outside, out var mirrored))
        {
            return;
        }

        if (Interactive is not null)
        {
            _list.InvalidateImage(mirrored);
        }
        else
        {
            Live?.InvalidateImage(mirrored);
        }

        _changed = true;
        _fullPaint = true;
    }

    // What changed in the display lists since the CPU presenter last drew, in device pixels, so it redraws that and not the window. Every
    // change that does not pass through a list's own damage (a new page, a new frame size, a picture that arrived, a media frame, the find bar,
    // a page laid out inside a safe area, a builder tree) marks the next frame as a full repaint instead.
    private readonly DamageRegion _pending = new();
    private bool _fullPaint = true;

    // What changed after a scroll that left a move in the pending damage. The engine drops a move as soon as anything else is added to a region, but a
    // change that comes after the scroll is in the new frame's coordinates, so it is drawn over the moved pixels and the move still holds.
    private readonly DamageRegion _afterMove = new();

    private void CollectDamage()
    {
        var damage = _list.Damage;
        if (_pending.MoveCount > 0 && _pending.Count > 0 && damage.MoveCount == 0)
        {
            _afterMove.Add(damage);
        }
        else
        {
            if (_afterMove.Count > 0)
            {
                // A second scroll, or a change before the move: what came after the first move can no longer be told apart.
                _pending.Add(_afterMove);
                _afterMove.Clear();
            }

            _pending.Add(damage);
        }

        _list.ClearDamage();
    }

    // Rastering a region has a fixed cost besides its pixels (the rasterizer walks the whole list for every call), so two damaged areas far
    // apart are drawn as one rectangle only when the pixels between them cost less than that fixed cost. About a millisecond of text-heavy
    // drawing, measured on a data table at 1x.
    private const long MergeWastePixels = 40_000;

    /// <summary>
    /// Takes the areas to redraw for the next CPU frame. False means draw the whole window; true gives the areas in window pixels (none: nothing
    /// visible changed), each with a pixel of margin, apart from each other and ordered as found. Either way the damage is consumed.
    /// </summary>
    /// <param name="regions">Receives the rectangles; cleared first.</param>
    internal bool TakePaintRegions(List<RectI> regions) => TakePaintRegions(regions, out _);

    /// <summary>
    /// As <see cref="TakePaintRegions(List{RectI})"/>, and when a scroll left a move in the damage (the pixels of one container shifted by whole
    /// device pixels) also says which pixels of the frame the window already shows, so the presenter copies them and draws only the rest of the
    /// areas.
    /// </summary>
    /// <param name="regions">Receives the rectangles; cleared first.</param>
    /// <param name="copy">The copy to make before drawing the areas; <see cref="PixelCopy.IsEmpty"/> when there is none.</param>
    internal bool TakePaintRegions(List<RectI> regions, out PixelCopy copy)
    {
        regions.Clear();
        copy = default;
        var full = _fullPaint || Interactive is null || Bar is not null || Overlay is not null || OriginX != 0 || OriginY != 0 || FrameSize != (_width, _height);
        _fullPaint = false;
        if (!full)
        {
            for (var i = 0; i < _pending.Count; i++)
            {
                var r = _pending[i];
                var x0 = (int)Math.Floor(Math.Max(r.X * _scale, -1e9f)) - 1;
                var y0 = (int)Math.Floor(Math.Max(r.Y * _scale, -1e9f)) - 1;
                var x1 = (int)Math.Ceiling(Math.Min(r.Right * _scale, 1e9f)) + 1;
                var y1 = (int)Math.Ceiling(Math.Min(r.Bottom * _scale, 1e9f)) + 1;
                if (x1 > x0 && y1 > y0)
                {
                    regions.Add(new RectI(x0, y0, x1 - x0, y1 - y0));
                }
            }

            if (_pending.MoveCount > 0 && _pending.GetMove(0).TryToDevicePixels(_scale, out var dst, out var dx, out var dy))
            {
                // The part of the destination whose source is also in the frame.
                var x0 = Math.Max(Math.Max(dst.X, 0), dx);
                var y0 = Math.Max(Math.Max(dst.Y, 0), dy);
                var x1 = Math.Min(Math.Min(dst.Right, _width), _width + dx);
                var y1 = Math.Min(Math.Min(dst.Bottom, _height), _height + dy);
                if (x1 > x0 && y1 > y0)
                {
                    copy = new PixelCopy(new RectI(x0, y0, x1 - x0, y1 - y0), dx, dy);
                }
            }

            MergeRegions(regions);
            if (_afterMove.Count > 0)
            {
                var strips = regions.Count;
                for (var i = 0; i < _afterMove.Count; i++)
                {
                    var r = _afterMove[i];
                    var x0 = (int)Math.Floor(Math.Max(r.X * _scale, -1e9f)) - 1;
                    var y0 = (int)Math.Floor(Math.Max(r.Y * _scale, -1e9f)) - 1;
                    var x1 = (int)Math.Ceiling(Math.Min(r.Right * _scale, 1e9f)) + 1;
                    var y1 = (int)Math.Ceiling(Math.Min(r.Bottom * _scale, 1e9f)) + 1;
                    if (x1 > x0 && y1 > y0)
                    {
                        regions.Add(new RectI(x0, y0, x1 - x0, y1 - y0));
                    }
                }

                if (copy.IsEmpty)
                {
                    MergeRegions(regions);
                }
                else
                {
                    // Drawn whole after the copy, so apart from the strips (which would cut them at the copied part).
                    var later = regions.GetRange(strips, regions.Count - strips);
                    regions.RemoveRange(strips, regions.Count - strips);
                    MergeRegions(later);
                    regions.AddRange(later);
                    copy = copy with { WholeFrom = strips };
                }
            }
        }

        _pending.Clear();
        _afterMove.Clear();
        return !full;
    }

    // Joins the pairs that overlap or whose union wastes little, until none is left.
    internal static void MergeRegions(List<RectI> regions)
    {
        var merged = true;
        while (merged && regions.Count > 1)
        {
            merged = false;
            for (var i = 0; i < regions.Count && !merged; i++)
            {
                for (var j = i + 1; j < regions.Count; j++)
                {
                    var a = regions[i];
                    var b = regions[j];
                    var x0 = Math.Min(a.X, b.X);
                    var y0 = Math.Min(a.Y, b.Y);
                    var x1 = Math.Max(a.Right, b.Right);
                    var y1 = Math.Max(a.Bottom, b.Bottom);
                    var union = (long)(x1 - x0) * (y1 - y0);
                    var overlap = a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
                    if (overlap || union - ((long)a.Width * a.Height) - ((long)b.Width * b.Height) <= MergeWastePixels)
                    {
                        regions[i] = new RectI(x0, y0, x1 - x0, y1 - y0);
                        regions.RemoveAt(j);
                        merged = true;
                        break;
                    }
                }
            }
        }
    }

    /// <summary>Asks for the next CPU frame to be drawn in full.</summary>
    internal void RequestFullPaint() => _fullPaint = true;

    internal bool TakeChanged()
    {
        TakeMediaPaint();
        var changed = _changed;
        _changed = false;
        return changed;
    }

    private InputOutcome _lastOutcome;

    /// <summary>
    /// True while the latest change of the page was the caret's blink and nothing else (the clock advanced, no input, no edit, no layout). Work that
    /// only depends on the page's content, such as describing a form to the system, has nothing new to look at then; on a page of tens of
    /// thousands of elements that work is milliseconds per blink.
    /// </summary>
    internal bool CaretOnlyFrame { get; private set; }

    /// <summary>
    /// True while the latest change of the page was a running animation's step of transforms and opacities and nothing else. Those move boxes and
    /// fade them, so the tree a screen reader walks is the same; what is under a still pointer can differ.
    /// </summary>
    internal bool AnimationOnlyFrame => _lastOutcome != InputOutcome.None && (_lastOutcome & ~InputOutcome.Animated) == 0;

    /// <summary>True from any change other than a caret blink until the window has looked at the page again (see <see cref="CaretOnlyFrame"/>).</summary>
    internal bool ContentDirty { get; set; } = true;

    /// <summary>The viewport size in device pixels the page was last created for.</summary>
    internal (int Width, int Height, float Scale) Size => (_width, _height, _scale);

    /// <summary>Where the page's top left is in the window, in device pixels: the safe area's offset when the page is laid out inside it, else 0.</summary>
    internal int OriginX { get; private set; }

    /// <summary>See <see cref="OriginX"/>.</summary>
    internal int OriginY { get; private set; }

    /// <summary>The size in device pixels of the frame the page is drawn into: the page's own size plus the safe-area insets around it.</summary>
    internal (int Width, int Height) FrameSize => _windowWidth > 0 && _windowHeight > 0 ? (_windowWidth, _windowHeight) : (_width, _height);

    private int _windowWidth;
    private int _windowHeight;

    /// <summary>Places the page in the window. The page's own size is the one given to <c>Prepare</c>.</summary>
    internal void SetFrame(int originX, int originY, int windowWidth, int windowHeight)
    {
        if (originX == OriginX && originY == OriginY && windowWidth == _windowWidth && windowHeight == _windowHeight)
        {
            return;
        }

        OriginX = originX;
        OriginY = originY;
        _windowWidth = windowWidth;
        _windowHeight = windowHeight;
        _changed = true;
        _fullPaint = true;
    }

    private double Cx(float x) => (x - OriginX) / _scale;

    private double Cy(float y) => (y - OriginY) / _scale;

    /// <summary>
    /// The host time (milliseconds, the clock given to <see cref="Prepare"/> and <see cref="Advance"/>) at which the page next needs a frame without
    /// any input: a frame time ahead while a transition or animation runs, the next caret blink while a text field has focus, else infinity.
    /// </summary>
    internal double NextWake(double now)
    {
        if (Interactive is not { } p)
        {
            return double.PositiveInfinity;
        }

        // A drag in progress repeats dragover every 350 ms while the pointer is still (HTML 6.11.5), so the clock has to run for it.
        var wake = Math.Min(Math.Min(TouchWake(now), ComposeEndWake), OtherAnimating(p) ? now + 16 : p.NextCaretBlinkTime(now));
        // Animated images ask for a frame only when one is due, so a GIF at ten frames a second wakes the loop ten times a second, not sixty.
        wake = Math.Min(wake, p.NextImageFrameTime);
        // The page trims inside Advance once it has been still for IdleTrim; asking for that time here is what keeps the loop from needing a timer of its own.
        wake = Math.Min(wake, p.NextIdleTrimTime(now));
        return p.IsDragging ? Math.Min(wake, now + 350) : wake;
    }

    // Whether something other than an animated image keeps the page animating (a transition, an animation, a smooth scroll, a nested document):
    // IsAnimating also counts images, which are woken by their own frame time, so ask it with the images held.
    private static bool OtherAnimating(InteractivePage p)
    {
        var held = p.AnimationsPaused;
        p.AnimationsPaused = true;
        try
        {
            return p.IsAnimating;
        }
        finally
        {
            p.AnimationsPaused = held;
        }
    }

    /// <summary>Picks up changes made to the page outside input handling (a timer callback that edits the DOM).</summary>
    internal void Sync()
    {
        if (Interactive is not null)
        {
            Apply(InputOutcome.None);
        }
    }

    /// <summary>
    /// Records that a scroll position moved outside input handling (a harness or component scroll-into-view), so the retained display list is patched
    /// and the next frame shows it. The next <see cref="Apply"/> (input, <see cref="Sync"/>) folds it in.
    /// </summary>
    internal void NoteScrolled()
    {
        Quiet(InputOutcome.Scrolled);
        _changed = true;
    }

    internal double Now => _now;

    /// <summary>Makes sure the page exists at this size: creates it the first time and resizes it in place after that.</summary>
    internal void Prepare(int width, int height, float scale, double nowMs)
    {
        var page = _html is not null || _components is not null;
        if (Draw is not null && !page && _tree is null)
        {
            // A hand-built display list: nothing to lay out.
            return;
        }

        if (Draw is not null && width == _width && height == _height && scale == _scale)
        {
            return;
        }

        _width = width;
        _height = height;
        _scale = scale;
        var w = Math.Max(1.0, width / (double)scale);
        var h = Math.Max(1.0, height / (double)scale);
        if (page && Interactive is { } existing && Draw is not null)
        {
            // Same page, new size: listeners, focus, typed values, scroll positions and running transitions carry over.
            var outcome = existing.SetViewport(w, h, scale);
            _paint = new PaintOptions(w, h) { Scroll = existing.Page.Scroll, Images = PageImageSource, Fonts = _options.Fonts.Provider, DevicePixelRatio = scale };
            Apply(outcome | InputOutcome.Relaid);
            _changed = true;
            _fullPaint = true;
            if (w != ViewportCss.Width || h != ViewportCss.Height)
            {
                // CSSOM View: resize fires once when the viewport's size has changed, not for every frame or for a change of scale alone.
                ViewportCss = (w, h);
                DispatchWindowEvent("resize");
            }

            return;
        }

        _list.ClearDamage();
        _pending.Clear();
        _afterMove.Clear();
        _fullPaint = true;
        ViewportCss = (w, h);
        if (page)
        {
            var hp = new HtmlPageOptions(_options.Fonts.Provider)
            {
                ViewportWidth = w,
                ViewportHeight = h,
                Images = PageImageSource,
                Replaced = MakeResolver(),
                DevicePixelRatio = scale,
                Scrollbars = _options.Scrollbars,
                FormTheme = _options.FormTheme,
                // iOS Safari draws no handle on a text area and cannot resize one; Android and the desktops do.
                ResizeHandles = !OperatingSystem.IsIOS(),
                BaseUrl = _options.BaseUrl,
                StylesheetBytes = _options.StylesheetBytes,
                Media = _media,
                SystemColors = _systemColors,
                Environment = _environment,
            };
            var interaction = new InteractionOptions { AnimationStartTime = nowMs, WrapTabNavigation = _options.WrapTabNavigation, DragAndDrop = true, IdleTrimMs = _options.IdleTrim.TotalMilliseconds };
            var document = _components is not null ? _components.Document : MutableDocument.Parse(_html!);
            if (_components is null)
            {
                // A new document: what the old one's images announced does not apply to it.
                _imageStates.Clear();
                _unannounced = 0;
            }

            ReadBase(document);
            var made = InteractivePage.Create(document, hp, interaction);
            Interactive = made;
            ResetSelectionState();
            WatchSelection(made);
            WatchLinks(made);
            WatchAutofill(made);
            WatchDrags(made);
            made.FormHost = _formHost;
            made.AnimationsPaused = _pageHidden;
            made.SpellingHost = _spellingHost;
            ApplyVisited(made);
            WatchMedia(made);
            _now = nowMs;
            _paint = new PaintOptions(w, h) { Scroll = made.Page.Scroll, Images = PageImageSource, Fonts = _options.Fonts.Provider, DevicePixelRatio = scale };
            made.Repaint(_painter, _list, _paint); // not Painter.Paint: nested documents (iframe, object, embed) are painted only by the page
            _components?.Attach(this, made);
        }
        else
        {
            if (Live is null)
            {
                Live = new LivePage(_tree!, new LivePageOptions(_options.Fonts.Provider) { ViewportWidth = w, ViewportHeight = h, Images = PageImageSource, DevicePixelRatio = scale });
            }
            else
            {
                Live.Resize(w, h);
            }

            Live.Flush();
            _now = nowMs;
        }

        Creations++;
        _changed = true;
        _generation = Interactive?.Generation ?? -1;
        Draw = new PageDraw(page ? _list.Current : Live!.Display.Current, _options.Images);
        if (_options.Setup is { } setup)
        {
            setup(this);
            if (Interactive is { } setUp)
            {
                // Setup may have set control values or focus; paint them now, so the first frame shows what it made.
                setUp.Repaint(_painter, _list, _paint);
                _list.ClearDamage();
                Draw = new PageDraw(_list.Current, _options.Images);
            }
        }

        if (_components is { HasWork: true })
        {
            Apply(InputOutcome.None);
        }

        AnnounceImages();
    }

    /// <summary>
    /// Makes the page lay out again on the next frame, for an image whose size changed through <see cref="PageImages.Replace"/>. An HTML page is
    /// created anew (its focus and field values are lost); a builder page is repainted. Same-size replacements need nothing: pixels are read every frame.
    /// </summary>
    public void Refresh()
    {
        if (_html is not null || _components is not null)
        {
            Draw = null;
            Interactive = null;
        }
        else
        {
            Live?.Repaint();
        }
    }

    /// <summary>Moves the page's clock to <paramref name="nowMs"/> (view time in milliseconds) and updates what animates.</summary>
    internal void Advance(double nowMs)
    {
        if (Draw is null)
        {
            return;
        }

        _now = nowMs;
        if (Interactive is { } page)
        {
            AdvanceTouch(nowMs);
            var dirtyBefore = ContentDirty;
            // Asking first tells a trim the page does inside Advance from one it did not do (a change since the last look restarts the delay).
            var trimDue = _options.IdleTrim > TimeSpan.Zero && page.NextIdleTrimTime(nowMs) <= nowMs;
            Apply(page.Advance(nowMs));
            if (trimDue && double.IsPositiveInfinity(page.NextIdleTrimTime(nowMs)))
            {
                ReturnMemory();
            }

            // A frame that only moved the caret's blink changes nothing a form description or a screen reader would see.
            CaretOnlyFrame = _lastOutcome == InputOutcome.EditChanged;
            if (CaretOnlyFrame)
            {
                ContentDirty = dirtyBefore;
            }
        }
        else
        {
            Live!.Flush();
            Draw = new PageDraw(Live.Display.Current, _options.Images);
        }
    }

    /// <summary>Brings the display list up to date after an input or a clock step.</summary>
    private void Apply(InputOutcome outcome)
    {
        var page = Interactive!;
        CaretOnlyFrame = false;
        ContentDirty = true;
        // The toggle and close events a dialog or popover change queued while the input was handled run now, as a browser's tasks would.
        outcome |= page.DispatchQueuedEvents();
        // Edits made to the document (the components', or a host's through MutableDocument, from a listener, a timer or a posted action) show now,
        // with the focus and hover changes they cause.
        outcome |= page.Flush();
        outcome |= _quietOutcome;
        _quietOutcome = InputOutcome.None;
        outcome |= FollowPendingLink(page);

        // A listener that edits the page (SetTextContent and the like) lays it out again inside the dispatch; the generation shows it
        // even when the input's own outcome does not.
        if (page.Generation != _generation)
        {
            _generation = page.Generation;
            outcome |= InputOutcome.Relaid;
        }

        _lastOutcome = outcome;
        if (outcome != InputOutcome.None)
        {
            _changed = true;
        }

        // A scroll is patched into the last paint first: the list then already stands at the new position, so a repaint for what else changed (the row
        // under the pointer after a wheel step gets its hover style) leaves damage for just those boxes, and the scroll itself stays a move of pixels.
        var patched = (outcome & InputOutcome.Scrolled) != 0 ? _painter.PatchScroll(_list) : 0;
        if (patched > 0)
        {
            // Taken now, before the repaint adds its own damage to the list's, which would drop the move the scroll left.
            CollectDamage();
        }

        var selectionRepaint = _selectionRepaint;
        _selectionRepaint = false;
        if ((outcome & (InputOutcome.Relaid | InputOutcome.EditChanged)) != 0 || selectionRepaint || patched < 0)
        {
            // A negative patch means the page gave its working memory back while it was still (IdleTrim), so there is nothing to patch: the list is
            // painted again at the new position. Without this a scroll after a pause moves the layout and leaves the old picture on screen.
            page.Repaint(_painter, _list, _paint);
        }
        else if ((outcome & InputOutcome.Animated) != 0)
        {
            page.PatchAnimations(_painter, _list);
        }

        CollectDamage();
        Draw = new PageDraw(_list.Current, _options.Images);
        UpdateSelectionOverlay(page, outcome);
        if (_quietOutcome != InputOutcome.None)
        {
            // The overlay measured a field's caret by moving it: draw the field as it ended up.
            var late = _quietOutcome;
            _quietOutcome = InputOutcome.None;
            _changed = true;
            if ((late & (InputOutcome.Relaid | InputOutcome.EditChanged)) != 0)
            {
                page.Repaint(_painter, _list, _paint);
                CollectDamage();
                Draw = new PageDraw(_list.Current, _options.Images);
            }
        }

        if (_components is { HasWork: true })
        {
            // Events held while a commit was applied, focus requests and freed nodes: run them, then show what they changed.
            _components.Settle();
            if (page.HasPendingChanges || page.Generation != _generation)
            {
                Apply(InputOutcome.None);
            }
        }

        AnnounceImages();
    }

    /// <summary>Whether an element with this name exists (an <c>id</c> or a form control's <c>name</c> in HTML; <c>SetName</c> in a builder tree).</summary>
    /// <param name="name">The name.</param>
    public bool Has(string name) => Interactive is { } p ? !p.FindElement(name).IsNull : Live is not null && !Live.Styled.FindByName(name).IsNull;

    /// <summary>The text of a named element, or null when there is none.</summary>
    /// <param name="name">The name.</param>
    public string? TextOf(string name)
    {
        if (Interactive is { } p)
        {
            var n = p.FindElement(name);
            if (n.IsNull)
            {
                return null;
            }

            // A text field's text is what was typed into it, not its (empty) content.
            return n.LocalName is "input" or "textarea" ? p.GetValue(n) : p.GetTextContent(n);
        }

        return null;
    }

    /// <summary>The box of a named element in device pixels, or null when there is none (builder pages report none).</summary>
    /// <param name="name">The name.</param>
    public (float X, float Y, float W, float H)? BoundsOf(string name)
    {
        if (Interactive is not { } p)
        {
            return null;
        }

        var n = p.FindElement(name);
        if (n.IsNull)
        {
            return null;
        }

        var r = p.Layout.GetBoundingClientRect(n);
        return ((float)(r.X * _scale) + OriginX, (float)(r.Y * _scale) + OriginY, (float)(r.Width * _scale), (float)(r.Height * _scale));
    }

    /// <summary>The state flags of a named element: <c>hover active focus disabled</c> joined by spaces.</summary>
    /// <param name="name">The name.</param>
    public string StatesOf(string name)
    {
        if (Interactive is not { } p)
        {
            return "";
        }

        var n = p.FindElement(name);
        if (n.IsNull)
        {
            return "";
        }

        var s = new List<string>(3);
        if (p.HoveredElement == n)
        {
            s.Add("hover");
        }

        if (p.ActiveElement == n)
        {
            s.Add("active");
        }

        if (p.FocusedElement == n)
        {
            s.Add("focus");
        }

        return string.Join(' ', s);
    }

    /// <summary>Clicks a named element the way <c>element.click()</c> does (events and activation, no hit test).</summary>
    /// <param name="name">The name.</param>
    /// <returns>False when there is no such element.</returns>
    public bool Click(string name)
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        var n = p.FindElement(name);
        if (n.IsNull)
        {
            return false;
        }

        Apply(p.Click(n, _now));
        return true;
    }

    /// <summary>Clicks an element the way <c>element.click()</c> does (events and activation, no hit test).</summary>
    internal void ClickNode(Node element)
    {
        if (Interactive is { } p)
        {
            Apply(p.Click(element, _now));
        }
    }

    /// <summary>Gives an element keyboard focus the way a script's <c>focus()</c> does. True when it has focus afterwards.</summary>
    internal bool FocusNode(Node element)
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        Apply(p.Focus(element, FocusReason.Script));
        return p.FocusedElement == element;
    }

    /// <summary>Focuses a node of the mutable document by identity, so no snapshot node is needed.</summary>
    internal bool FocusNode(MutableNode element, bool? focusVisible = null)
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        Apply(focusVisible is null ? p.Focus(element, FocusReason.Script) : p.Focus(p.NodeOf(element), false, focusVisible));
        return p.FocusedMutableNode == element;
    }

    /// <summary>Selects all the text of the focused text field.</summary>
    internal void SelectAll()
    {
        if (Interactive is { } p)
        {
            Apply(p.SelectAll());
        }
    }

    /// <summary>Sets the selection (or, when both ends are equal, the caret) of a text field. True when the field exists.</summary>
    internal bool SetSelection(Node control, int start, int end)
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        Apply(p.SetSelection(control, start, end));
        return true;
    }

    /// <summary>Whether a pointer at this device position is over something of the page other than the empty background.</summary>
    public bool Covers(float x, float y)
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        var hit = p.ElementFromPoint(Cx(x), Cy(y));
        return !hit.IsNull && hit.LocalName is not ("html" or "body");
    }

    /// <summary>Sends a pointer event at a device position. True when the page took it.</summary>
    internal bool Pointer(PointerAction action, float x, float y, int button, KeyModifiers modifiers = KeyModifiers.None)
    {
        if (Interactive is not { } p || _osDragRunning)
        {
            // The system's drag owns the pointer until it ends; a release or move that still reaches the window is not the page's.
            return false;
        }

        var covers = Covers(x, y);
        // The DOM's `buttons` is the set held at the time of the event: a move during a press carries it (a scrollbar thumb drag ends when it is
        // missing), a press includes the button just pressed, and a release no longer does.
        var changed = button == 2 ? MouseButtons.Secondary : button == 1 ? MouseButtons.Auxiliary : MouseButtons.Primary;
        if (action == PointerAction.Down)
        {
            _buttonsDown |= changed;
        }
        else if (action == PointerAction.Up)
        {
            _buttonsDown &= ~changed;
        }

        var buttons = _buttonsDown;
        // A press on a resize handle starts a resize, not a text selection; the selection code would also edit the document under the drag.
        var onHandle = action == PointerAction.Down && button == 0 && p.IsOverResizeHandle(Cx(x), Cy(y));
        var outcome = p.HandlePointer(new PointerInput { Action = action, X = Cx(x), Y = Cy(y), Button = button, Buttons = buttons, Modifiers = modifiers, Time = _now, PointerType = "mouse" });
        NoteContextMenuRequest(action, button, outcome);
        if (action == PointerAction.Move && p.IsDragging && OutsideWindow(x, y))
        {
            // The page's drag went past the window's edge: the system's drag takes over.
            HandOverDrag(p);
        }

        if (action == PointerAction.Down && button == 0 && !onHandle)
        {
            EndTouchSelection(collapse: false);
            SelectionPress(p, x, y, modifiers, outcome);
        }
        else if (action == PointerAction.Move && _selecting && (buttons & MouseButtons.Primary) != 0)
        {
            SelectionDrag(p, x, y);
        }
        else if (action == PointerAction.Up)
        {
            _selecting = false;
        }

        Apply(outcome);
        return covers || action == PointerAction.Up && (outcome & InputOutcome.DefaultPrevented) != 0;
    }

    /// <summary>Sends a wheel step at a device position. True when the page took it.</summary>
    internal bool Wheel(float x, float y, float dx, float dy, KeyModifiers modifiers = KeyModifiers.None)
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        var covers = Covers(x, y);
        Apply(p.HandleWheel(new WheelInput { X = Cx(x), Y = Cy(y), DeltaX = dx, DeltaY = dy, Mode = WheelDeltaMode.Pixel, Buttons = _buttonsDown, Modifiers = modifiers, Time = _now }));
        return covers;
    }

    /// <summary>The viewport's size in CSS pixels, as <c>window.innerWidth</c> and <c>innerHeight</c> report it; zero before the first layout.</summary>
    internal (double Width, double Height) ViewportCss { get; private set; }

    /// <summary>Page Visibility: true while the window is minimized or hidden, which is what <c>document.hidden</c> reports.</summary>
    internal bool PageHidden
    {
        get => _pageHidden;
        set
        {
            _pageHidden = value;
            // Animated images wait while nothing is shown, and carry on from the frame they hold.
            if (Interactive is { } p)
            {
                p.AnimationsPaused = value;
                if (value)
                {
                    // Nothing is on screen, so nobody waits for the next change: give the memory back now. Showing the window again
                    // draws the whole page, which is why the frame after it is the same as before the trim.
                    TrimNow();
                }
            }
        }
    }

    /// <summary>Trims the page's memory now (the window is hidden or the app went to the background), unless <see cref="PageOptions.IdleTrim"/> is zero.</summary>
    internal void TrimNow()
    {
        if (Interactive is { } p && _options.IdleTrim > TimeSpan.Zero)
        {
            p.TrimMemory();
            ReturnMemory();
        }
    }

    private bool _pageHidden;

    // The trim only drops references; the process keeps the pages until the collector has run and compacted, so a trim that never collects leaves the
    // resident size where it was, and a collection that does not decommit leaves the freed pages mapped. Once, on the way into idle, a blocking
    // aggressive collection (it compacts and releases what it frees) is cheap next to the memory it hands back.
    private void ReturnMemory()
    {
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        // The GPU keeps upload and readback blocks for the next change too; the device frees the ones nothing uses.
        GpuTrim?.Invoke();
        Trimmed?.Invoke();
    }

    /// <summary>Raised after the page trimmed its memory; the window drops the CPU presenter's surfaces then.</summary>
    internal Action? Trimmed { get; set; }

    /// <summary>Gives the GPU device's idle memory back; set by the drawer that owns the device, null on the CPU path.</summary>
    internal Action? GpuTrim { get; set; }

    /// <summary>Dispatches an event that bubbles from the document to the window, such as <c>visibilitychange</c> or <c>fullscreenchange</c>, and lets the page settle what its listeners changed.</summary>
    internal void DispatchDocumentEvent(string type)
    {
        if (Interactive is not { } p)
        {
            return;
        }

        p.Events.Dispatch(new OneRender.Interaction.DomEvent(type, true, false), p.DocumentTarget);
        Apply(InputOutcome.None);
    }

    /// <summary>Dispatches a plain event of a type such as <c>beforeprint</c> at the page's window, and lets the page settle what its listeners changed.</summary>
    internal void DispatchWindowEvent(string type)
    {
        if (Interactive is not { } p)
        {
            return;
        }

        p.Events.Dispatch(new OneRender.Interaction.DomEvent(type), OneRender.Interaction.EventTarget.Window);
        Apply(InputOutcome.None);
    }

    /// <summary>
    /// Sends a wheel step made with the zoom modifier held, and says whether the page left it alone (did not cancel it), so the window zooms.
    /// A browser's default action for such a step is zoom, not scroll; the page's engine scrolls for every wheel step, so the viewport is put back
    /// where it was when the step is the zoom's.
    /// </summary>
    internal bool WheelForZoom(float x, float y, float dx, float dy, KeyModifiers modifiers)
    {
        if (Interactive is not { } p)
        {
            return true;
        }

        // HostConsumed: the page's listeners see the step, but the page itself does not scroll by it, since the window takes it as a zoom.
        var outcome = p.HandleWheel(new WheelInput { X = Cx(x), Y = Cy(y), DeltaX = dx, DeltaY = dy, Mode = WheelDeltaMode.Pixel, Buttons = _buttonsDown, Modifiers = modifiers, Time = _now, HostConsumed = true });
        var prevented = (outcome & InputOutcome.DefaultPrevented) != 0;
        Apply(outcome);
        return !prevented;
    }

    /// <summary>
    /// Sends a key. True when a page element has focus (so the key is the page's). <paramref name="composing"/> is true while an input method
    /// owns the key (UI Events <c>isComposing</c>): listeners see it as a composing key and the page does not act on it. A key that types a character
    /// is not composing: the character reaches the field as text, not through the key (<paramref name="typesText"/>: the page sees the key, and the
    /// key does not edit the field itself, and a listener that cancels the key also cancels that text).
    /// </summary>
    internal bool Key(string key, string? code, bool down, KeyModifiers modifiers, bool composing = false, bool typesText = false)
    {
        LastKeyPrevented = false;
        if (Interactive is not { } p)
        {
            return false;
        }

        var hadFocus = !p.FocusedElement.IsNull;
        if (down && _touchSelecting && key is not ("Shift" or "Control" or "Alt" or "Meta" or "AltGraph" or "CapsLock"))
        {
            // Typing, deleting or moving the caret ends a touch selection's handles and menu, as it does on a phone.
            EndTouchSelection(collapse: false);
        }

        // With wrapping off, Shift+Tab on the first stop must leave the page as Tab on the last does. OneRender's page hands focus straight back at the
        // last stop in that case (it assumes a host with no controls of its own), so note the case here and clear focus after the key has run.
        var leavesAtStart = down && !_options.WrapTabNavigation && key == "Tab" && modifiers == KeyModifiers.Shift && hadFocus && IsFirstTabStop(p, p.FocusedElement);
        // A key whose character arrives as text next is dispatched as it happened: keydown and keypress with isComposing false, which a listener may
        // cancel (a cancelled key also cancels the text that follows, UI Events). OneRender leaves the typing to that text, so the key edits nothing itself.
        var outcome = p.HandleKey(new KeyInput { Down = down, Key = key, Code = code, Modifiers = modifiers, IsComposing = composing, TextFollows = typesText && down, Time = _now });

        if (leavesAtStart && (outcome & InputOutcome.DefaultPrevented) == 0)
        {
            outcome |= p.Blur();
        }

        LastKeyPrevented = (outcome & InputOutcome.DefaultPrevented) != 0;
        if (down && !LastKeyPrevented)
        {
            outcome |= SelectionKey(p, key, modifiers);
        }

        Apply(outcome);
        return hadFocus || !p.FocusedElement.IsNull;
    }

    private static bool IsFirstTabStop(InteractivePage p, Node element)
    {
        var order = p.GetTabOrder();
        return order.Length > 0 && order[0].Equals(element);
    }

    /// <summary>Whether an input method's composition is open in the page.</summary>
    internal bool IsComposing => Interactive is { } p && p.IsComposing;

    /// <summary>Inserts typed text into the focused editable element. True when one had focus.</summary>
    internal bool Text(string text)
    {
        if (Interactive is not { } p || p.FocusedElement.IsNull)
        {
            return false;
        }

        if (_touchSelecting)
        {
            EndTouchSelection(collapse: false);
        }

        if (p.IsComposing)
        {
            // Text that arrives while a composition is open is the input method's result. Some systems clear the preedit first and send the
            // text after it (the pending end waits for it); others send the result first and clear the preedit after (Windows). Either way
            // the composition ends with that text (UI Events: compositionend carries the committed string), not with an empty one followed by a
            // separate insertion, and a preedit cleared afterwards finds nothing left to end.
            _composeEndPending = false;
            Apply(p.CompositionEnd(text, _now));
            return true;
        }

        _composeEndPending = false;
        Apply(p.InsertText(text, _now));
        return true;
    }

    // An empty preedit while composing ends the composition, but whether it was cancelled or committed is told by the text event that may
    // follow it. Input methods send the two together, yet the system may hand them to the app in separate turns, so the end waits a short
    // while for the text (a cancel shows its end that much later) and ends at once on any event that is not text.
    private bool _composeEndPending;
    private double _composeEndDue;

    /// <summary>How long a cleared preedit waits for the text that may commit it, in milliseconds.</summary>
    internal const double ComposeEndGrace = 50;

    /// <summary>
    /// Ends a composition whose preedit was cleared and for which no committed text followed: the input method cancelled it.
    /// </summary>
    /// <param name="force">End it now; false ends it only once the grace for the text has passed.</param>
    internal void EndPendingComposition(bool force = true)
    {
        if (!_composeEndPending || (!force && _now < _composeEndDue))
        {
            return;
        }

        _composeEndPending = false;
        if (Interactive is { } p && p.IsComposing)
        {
            Apply(p.CompositionEnd("", _now));
        }
    }

    /// <summary>When a cleared preedit gives up waiting for its text, or infinity when none waits.</summary>
    internal double ComposeEndWake => _composeEndPending ? _composeEndDue : double.PositiveInfinity;

    /// <summary>Starts or updates an input-method preedit in the focused text field. True when one had focus.</summary>
    internal bool Compose(string preedit, int cursorStart, int cursorEnd)
    {
        if (Interactive is not { } p || p.FocusedElement.IsNull)
        {
            return false;
        }

        if (_touchSelecting)
        {
            EndTouchSelection(collapse: false);
        }

        if (string.IsNullOrEmpty(preedit))
        {
            if (p.IsComposing && !_composeEndPending)
            {
                _composeEndPending = true;
                _composeEndDue = _now + ComposeEndGrace;
            }

            return true;
        }

        _composeEndPending = false;
        Apply(p.CompositionUpdate(preedit, cursorStart, -1, -1, _now));
        return true;
    }

    /// <summary>
    /// Takes focus off a focused text field. Used when the system hid the soft keyboard by itself (the user pressed Back or the keyboard's
    /// own hide key): a field that stays focused would ask for the keyboard again when the page lays out in the room it left.
    /// </summary>
    internal void BlurTextField()
    {
        if (Interactive is not { } p || p.FocusedElement.IsNull || !p.TryGetCaretRect(out _))
        {
            return;
        }

        // Inside a dialog the focus goes to the dialog itself, as a browser's focus trap does when the field it held is hidden: Escape (the Back
        // gesture) has to find the dialog's own key handler, and a page whose focus is on the body would not reach it.
        for (var el = p.FocusedElement.Parent; !el.IsNull; el = el.Parent)
        {
            if (p.GetAttribute(el, "aria-modal") == "true" && p.GetAttribute(el, "tabindex") is not null)
            {
                Apply(p.Focus(el, FocusReason.Script));
                return;
            }
        }

        Apply(p.Blur());
    }

    /// <summary>The caret of the focused text field in device pixels (x, y, width, height), or null when no text field has focus.</summary>
    internal (int X, int Y, int W, int H)? TextCaretArea()
    {
        if (Interactive is not { } p || p.FocusedElement.IsNull || !p.TryGetCaretRect(out var r))
        {
            return null;
        }

        return ((int)(r.X * _scale) + OriginX, (int)(r.Y * _scale) + OriginY, Math.Max(1, (int)(r.Width * _scale)), Math.Max(1, (int)(r.Height * _scale)));
    }
}
