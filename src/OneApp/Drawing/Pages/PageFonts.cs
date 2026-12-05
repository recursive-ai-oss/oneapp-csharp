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
    private readonly FontLibrary _library;

    /// <summary>Creates an empty set of page fonts over the app's library.</summary>
    /// <param name="library">The library faces are shared with.</param>
    public PageFonts(FontLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        _library = library;
        // Generic keywords (monospace, serif, ...) and common names (Arial, Courier New, ...) map onto the packaged faces as in OneRender's default catalog;
        // families registered by the app are looked up first, so they win over an alias of the same name.
        Catalog = new FontCatalog(aliases: new PackagedAliases());
        Provider = new TextFontProvider(Catalog);
    }

    /// <summary>OneRender's font catalog.</summary>
    public FontCatalog Catalog { get; }

    /// <summary>The font provider a page is created with.</summary>
    public IFontProvider Provider { get; }

    /// <summary>
    /// Registers the faces that only supply characters the listed families lack, last so they never win over a family a page names: the opt-in fonts
    /// packages the app references (Noto scripts, CJK, emoji) and the symbol face of the base fonts package (arrows, stars, key symbols such as the
    /// command and shift signs). Without them those characters draw as empty boxes.
    /// </summary>
    /// <exception cref="TextLimitException">The library is full.</exception>
    public void AddFallbackFaces()
    {
        foreach (var package in OptionalFonts.Packages)
        {
            string? lastFile = null;
            byte[]? bytes = null;
            foreach (var info in package.Faces)
            {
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

    private void AddInfo(byte[] bytes, FontFaceInfo info)
    {
        var face = FontFace.Load(bytes, info.FaceIndex);
        _library.Add(face, info.Family);
        Catalog.AddFont(face, info.Family, info.Weight, info.Slant == FontSlant.Italic ? FontStyleKind.Italic : FontStyleKind.Normal, info.Stretch);
    }

    /// <summary>Loads a font file and registers its face for pages and for the app's text.</summary>
    /// <param name="fontData">The file's bytes (TrueType or OpenType).</param>
    /// <param name="family">The family name used in <c>font-family</c>; the font's own name when null.</param>
    /// <param name="faceIndex">Which face of a collection.</param>
    /// <returns>The face id in the app's <see cref="FontLibrary"/>.</returns>
    /// <exception cref="FontFormatException">The file is not a usable font.</exception>
    /// <exception cref="TextLimitException">The library is full or the file is over its limit.</exception>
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
        Catalog.AddFont(face, name, face.Weight, face.IsItalic ? FontStyleKind.Italic : FontStyleKind.Normal);
        return id;
    }

    private sealed class PackagedAliases : IFontFamilyAliases
    {
        public bool TryResolve(ReadOnlySpan<char> name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? family) => DefaultFonts.TryResolveFamily(name, out family);
    }
}
