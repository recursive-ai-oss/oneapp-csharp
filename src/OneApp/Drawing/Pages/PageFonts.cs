using OneFont;
using OneRender.Fonts;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Text;

namespace OneApp.Rendering;

/// <summary>
/// The fonts of a page, shared with the app's <see cref="FontLibrary"/>: each face is loaded once and the same <see cref="FontFace"/> object sits in
/// OneRender's catalog and in the library, so a page and an element-tree screen shape and draw with identical faces and glyph bitmaps.
/// </summary>
internal sealed class PageFonts
{
    // The largest installed emoji font read at start (Noto Color Emoji is about 10 MB, Segoe UI Emoji about 15 MB).
    private const long MaxEagerEmojiBytes = 48L << 20;

    private readonly FontLibrary _library;
    private readonly HashSet<string> _registered = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates an empty set of page fonts over the app's library.</summary>
    /// <param name="library">The library faces are shared with.</param>
    /// <param name="systemFonts">The installed fonts pages may name and fall back to; null for the packaged and app fonts only.</param>
    public PageFonts(FontLibrary library, SystemFontIndex? systemFonts = null)
    {
        ArgumentNullException.ThrowIfNull(library);
        _library = library;
        SystemFonts = systemFonts;
        // Generic keywords (monospace, serif, ...) and common names (Arial, Courier New, ...) map onto the packaged faces as in OneRender's default catalog;
        // families registered by the app are looked up first, so they win over an alias of the same name. The system's own UI, emoji and math keywords
        // map to installed fonts when there are any. Installed fonts are read under the engine's installed-font limits (FontCatalog.InstalledLimits, large enough
        // for a colour emoji collection of a couple of hundred megabytes); web fonts keep the stricter default.
        Catalog = new FontCatalog(aliases: new SystemFontAliases(systemFonts), systemFonts: systemFonts);
        TextProvider = new TextFontProvider(Catalog);
        Provider = TextProvider;
    }

    /// <summary>The installed fonts, or null when the app turned them off.</summary>
    public SystemFontIndex? SystemFonts { get; }

    /// <summary>OneRender's font catalog.</summary>
    public FontCatalog Catalog { get; }

    /// <summary>The font provider a page is created with.</summary>
    public IFontProvider Provider { get; }

    /// <summary>The same provider, for shaping text outside a page.</summary>
    public TextFontProvider TextProvider { get; }

    /// <summary>Whether a family name is one of the system's installed fonts and not a packaged or app font.</summary>
    /// <param name="family">A family name a resolved face reports.</param>
    public bool IsInstalled(string family) => SystemFonts is not null && !_registered.Contains(family) && SystemFonts.GetFaces(family).Count > 0;

    /// <summary>
    /// Registers the faces that only supply characters the listed families lack, last so they never win over a family a page names: the opt-in fonts
    /// packages the app references (Noto scripts, CJK, emoji) and the symbol face of the base fonts package (arrows, stars, key symbols such as the
    /// command and shift signs). Without them those characters draw as empty boxes.
    /// </summary>
    /// <exception cref="TextLimitException">The library is full.</exception>
    public void AddFallbackFaces()
    {
        // The platform's own colour emoji font (Noto Color Emoji, Segoe UI Emoji, Apple Color Emoji) draws emoji when the system has one; the packaged
        // Noto Color Emoji is the fallback for a system without. It is registered here, ahead of the symbol faces below, because those cover many emoji
        // characters in outline form and registered faces are tried before the installed-font fallback. Both carry the family name "Noto Color Emoji" on
        // Linux, so the packaged one is left out when the installed one is registered. A font too large to hold in memory (Apple's collection) stays on the
        // fallback path, which loads it on first use.
        var systemHasEmoji = false;
        if (SystemFonts?.LoadColourEmoji(MaxEagerEmojiBytes) is { } emoji && IsColourEmojiFamily(emoji.Family))
        {
            _library.Add(emoji.Face, emoji.Family);
            Catalog.AddFont(emoji.Face, emoji.Family, 400, FontStyleKind.Normal);
            systemHasEmoji = true;
        }

        foreach (var package in OptionalFonts.Packages)
        {
            string? lastFile = null;
            byte[]? bytes = null;
            foreach (var info in package.Faces)
            {
                if (systemHasEmoji && IsColourEmojiFamily(info.Family))
                {
                    continue;
                }

                if (!string.Equals(lastFile, info.FileName, StringComparison.Ordinal))
                {
                    bytes = info.ReadAllBytes();
                    lastFile = info.FileName;
                }

                AddInfo(bytes!, info);
            }
        }

        foreach (var info in DefaultFonts.FallbackFaces)
        {
            if (!OptionalFonts.Packages.Any(p => p.Faces.Any(f => f.Family == info.Family && f.Weight == info.Weight && f.Slant == info.Slant)))
            {
                AddInfo(info.ReadAllBytes(), info);
            }
        }
    }

    // The colour emoji families of the platforms and of common Linux packages (a monochrome "Noto Emoji" does not count).
    private static bool IsColourEmojiFamily(string family) =>
        family.Contains("Color Emoji", StringComparison.OrdinalIgnoreCase) || family.Contains("Segoe UI Emoji", StringComparison.OrdinalIgnoreCase)
        || family.Contains("Twemoji", StringComparison.OrdinalIgnoreCase) || family.Contains("EmojiOne", StringComparison.OrdinalIgnoreCase);

    private void AddInfo(byte[] bytes, FontFaceInfo info)
    {
        var face = FontFace.Load(bytes, info.FaceIndex);
        _library.Add(face, info.Family);
        _registered.Add(info.Family);
        Catalog.AddFont(face, info.Family, info.Weight, info.Slant == FontSlant.Italic ? FontStyleKind.Italic : FontStyleKind.Normal, info.Stretch);
    }

    /// <summary>Loads a font file and registers its face for pages and for the app's text.</summary>
    /// <param name="fontData">The file's bytes (TrueType or OpenType).</param>
    /// <param name="family">The family name used in <c>font-family</c>; the font's own name when null.</param>
    /// <param name="faceIndex">Which face of a collection.</param>
    /// <returns>The face id in the app's <see cref="FontLibrary"/>.</returns>
    /// <exception cref="FontFormatException">The file is not a usable font.</exception>
    /// <exception cref="TextLimitException">The library is full or the file is over <see cref="FontLibrary.MaxFontBytes"/>: fonts an app supplies are checked
    /// against that limit, while installed fonts are read under the engine's installed-font limits.</exception>
    public int Add(byte[] fontData, string? family = null, int faceIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(fontData);
        if (fontData.Length > FontLibrary.MaxFontBytes)
        {
            throw new TextLimitException($"A font file of {fontData.Length} bytes is over the limit of {FontLibrary.MaxFontBytes}.");
        }

        var face = FontFace.Load(fontData, faceIndex);
        var name = string.IsNullOrWhiteSpace(family) ? face.FamilyName : family.Trim();
        var id = _library.Add(face, name);
        _registered.Add(name);
        Catalog.AddFont(face, name, face.Weight, face.IsItalic ? FontStyleKind.Italic : FontStyleKind.Normal);
        return id;
    }
}
