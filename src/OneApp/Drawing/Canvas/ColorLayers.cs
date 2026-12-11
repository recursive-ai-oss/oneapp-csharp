using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using OneFont;

namespace OneApp.Rendering;

// The layered colour glyphs of a face (OpenType COLR base glyph and layer records with a CPAL palette), as the platform's own emoji font draws them
// where it keeps them as layers rather than pictures. The records every COLR version starts with are read, so a version 1 table's layered fallbacks
// work too; its paint graphs are not. A table that lies about its sizes answers "no layers", so a damaged font draws its plain outline.
internal sealed class ColorLayers
{
    private static readonly ConditionalWeakTable<FontFace, ColorLayers?> Cache = new();

    private readonly ReadOnlyMemory<byte> _colr;
    private readonly ReadOnlyMemory<byte> _cpal;
    private readonly int _baseCount;
    private readonly int _baseOffset;
    private readonly int _layerOffset;
    private readonly int _layerCount;
    private readonly int _entryCount;
    private readonly int _firstColor;
    private readonly int _colorOffset;

    private ColorLayers(ReadOnlyMemory<byte> colr, ReadOnlyMemory<byte> cpal)
    {
        _colr = colr;
        _cpal = cpal;
        var c = colr.Span;
        _baseCount = BinaryPrimitives.ReadUInt16BigEndian(c[2..]);
        _baseOffset = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(c[4..]), int.MaxValue);
        _layerOffset = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(c[8..]), int.MaxValue);
        _layerCount = BinaryPrimitives.ReadUInt16BigEndian(c[12..]);
        var p = cpal.Span;
        _entryCount = BinaryPrimitives.ReadUInt16BigEndian(p[2..]);
        _colorOffset = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(p[8..]), int.MaxValue);
        _firstColor = BinaryPrimitives.ReadUInt16BigEndian(p[12..]);
    }

    /// <summary>The layers of a face, or null when it has no usable COLR records and CPAL palette.</summary>
    public static ColorLayers? For(FontFace face)
    {
        if (Cache.TryGetValue(face, out var known))
        {
            return known;
        }

        ColorLayers? made = null;
        var colr = face.GetTable("COLR");
        var cpal = face.GetTable("CPAL");
        if (colr.Length >= 14 && cpal.Length >= 14)
        {
            var candidate = new ColorLayers(colr, cpal);
            if (candidate.Fits())
            {
                made = candidate;
            }
        }

        Cache.AddOrUpdate(face, made);
        return made;
    }

    private bool Fits() =>
        _baseCount > 0 && _entryCount > 0
        && (long)_baseOffset + (6L * _baseCount) <= _colr.Length
        && (long)_layerOffset + (4L * _layerCount) <= _colr.Length
        && (long)_colorOffset + (4L * (_firstColor + (long)_entryCount)) <= _cpal.Length;

    /// <summary>The layers of a glyph in drawing order (bottom first), each a glyph and a colour; false when the glyph is not a layered one.</summary>
    /// <param name="glyph">The base glyph.</param>
    /// <param name="layers">Receives the layers: the layer glyph and its straight RGBA colour, or null for the text colour.</param>
    public bool TryGetLayers(int glyph, out (int Glyph, Vector4? Color)[] layers)
    {
        layers = [];
        var c = _colr.Span;
        int lo = 0, hi = _baseCount - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) >> 1;
            var at = _baseOffset + (6 * mid);
            var id = BinaryPrimitives.ReadUInt16BigEndian(c[at..]);
            if (id == glyph)
            {
                int first = BinaryPrimitives.ReadUInt16BigEndian(c[(at + 2)..]);
                int count = BinaryPrimitives.ReadUInt16BigEndian(c[(at + 4)..]);
                if (count == 0 || first + count > _layerCount)
                {
                    return false;
                }

                layers = new (int, Vector4?)[count];
                for (var i = 0; i < count; i++)
                {
                    var l = _layerOffset + (4 * (first + i));
                    var g = BinaryPrimitives.ReadUInt16BigEndian(c[l..]);
                    var entry = BinaryPrimitives.ReadUInt16BigEndian(c[(l + 2)..]);
                    layers[i] = (g, entry == 0xFFFF ? null : ColorOf(entry));
                }

                return true;
            }

            if (id < glyph)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return false;
    }

    // Palette 0, entry n: stored blue, green, red, alpha. An entry past the palette is transparent.
    private Vector4? ColorOf(int entry)
    {
        if (entry >= _entryCount)
        {
            return new Vector4(0, 0, 0, 0);
        }

        var p = _cpal.Span;
        var at = _colorOffset + (4 * (_firstColor + entry));
        return new Vector4(p[at + 2] / 255f, p[at + 1] / 255f, p[at] / 255f, p[at + 3] / 255f);
    }
}
