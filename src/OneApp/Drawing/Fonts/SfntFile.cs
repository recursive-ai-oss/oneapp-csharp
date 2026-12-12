using System.Buffers.Binary;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace OneApp.Rendering;

/// <summary>What the font index keeps about one face, read from a few small tables without parsing the font.</summary>
internal sealed class IndexedFace
{
    public required string Path { get; init; }

    public required int FaceIndex { get; init; }

    /// <summary>The family a page names: the typographic family (name id 16) when the font has one, else name id 1.</summary>
    public required string Family { get; init; }

    /// <summary>The legacy family (name id 1) when it differs from <see cref="Family"/>, else null.</summary>
    public string? LegacyFamily { get; init; }

    public string? FullName { get; init; }

    public string? PostScriptName { get; init; }

    public int Weight { get; init; } = 400;

    public bool Italic { get; init; }

    /// <summary>CSS font-stretch percentage from the width class.</summary>
    public float Stretch { get; init; } = 100;

    /// <summary>OS/2 ulUnicodeRange1..4; all zero when the font does not say.</summary>
    public uint[] UnicodeRanges { get; init; } = new uint[4];

    public long FileLength { get; init; }
}

/// <summary>
/// Reads font files from disk the way a font index needs: the table directory, <c>name</c>, <c>OS/2</c> and <c>head</c> of each face, and single
/// code point lookups in <c>cmap</c>. Nothing is parsed beyond that; the face is loaded by the text engine only when text uses it. Every offset and
/// length comes from the file and is checked against the file's size before it is used.
/// </summary>
internal static class SfntFile
{
    private const int MaxFacesPerFile = 256;
    private const int MaxTables = 256;
    private const int MaxNameTable = 1 << 20;
    private const int MaxCmapTable = 4 << 20;

    /// <summary>Whether a file name has an extension of a font the text engine can load.</summary>
    public static bool IsFontFile(string path)
    {
        var ext = Path.GetExtension(path.AsSpan());
        return ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".otf", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".ttc", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".otc", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads the faces of a font file. A file that cannot be read or is not a font yields none.</summary>
    public static List<IndexedFace> ReadFaces(string path)
    {
        var faces = new List<IndexedFace>();
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = RandomAccess.GetLength(handle);
            if (length < 12)
            {
                return faces;
            }

            Span<byte> head = stackalloc byte[12];
            if (RandomAccess.Read(handle, head, 0) < 12)
            {
                return faces;
            }

            uint tag = BinaryPrimitives.ReadUInt32BigEndian(head);
            if (tag == 0x74746366) // ttcf
            {
                int count = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(head[8..]), MaxFacesPerFile);
                var offsets = new byte[count * 4];
                if (count == 0 || RandomAccess.Read(handle, offsets, 12) < offsets.Length)
                {
                    return faces;
                }

                for (int i = 0; i < count; i++)
                {
                    long off = BinaryPrimitives.ReadUInt32BigEndian(offsets.AsSpan(i * 4));
                    if (ReadFace(handle, path, length, off, i) is { } f)
                    {
                        faces.Add(f);
                    }
                }
            }
            else if (tag is 0x00010000 or 0x4F54544F or 0x74727565)
            {
                if (ReadFace(handle, path, length, 0, 0) is { } f)
                {
                    faces.Add(f);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // An unreadable file is simply not an installed font.
        }

        return faces;
    }

    private static IndexedFace? ReadFace(SafeFileHandle handle, string path, long length, long offset, int index)
    {
        if (offset < 0 || offset + 12 > length)
        {
            return null;
        }

        Span<byte> hdr = stackalloc byte[12];
        if (RandomAccess.Read(handle, hdr, offset) < 12)
        {
            return null;
        }

        int numTables = BinaryPrimitives.ReadUInt16BigEndian(hdr[4..]);
        if (numTables == 0 || numTables > MaxTables || offset + 12 + (16L * numTables) > length)
        {
            return null;
        }

        var dir = new byte[16 * numTables];
        if (RandomAccess.Read(handle, dir, offset + 12) < dir.Length)
        {
            return null;
        }

        (long Offset, long Length)? name = null, os2 = null, head = null, post = null;
        for (int i = 0; i < numTables; i++)
        {
            var rec = dir.AsSpan(i * 16, 16);
            uint t = BinaryPrimitives.ReadUInt32BigEndian(rec);
            long o = BinaryPrimitives.ReadUInt32BigEndian(rec[8..]);
            long l = BinaryPrimitives.ReadUInt32BigEndian(rec[12..]);
            if (o + l > length)
            {
                continue;
            }

            switch (t)
            {
                case 0x6E616D65: name = (o, l); break; // name
                case 0x4F532F32: os2 = (o, l); break; // OS/2
                case 0x68656164: head = (o, l); break; // head
                case 0x706F7374: post = (o, l); break; // post
            }
        }

        if (name is not { } nm || nm.Length < 6 || nm.Length > MaxNameTable)
        {
            return null;
        }

        var nameData = new byte[nm.Length];
        if (RandomAccess.Read(handle, nameData, nm.Offset) < nameData.Length)
        {
            return null;
        }

        var names = ReadNames(nameData);
        string? family16 = names.GetValueOrDefault(16);
        string? family1 = names.GetValueOrDefault(1);
        string? family = !string.IsNullOrWhiteSpace(family16) ? family16 : family1;
        if (string.IsNullOrWhiteSpace(family))
        {
            return null;
        }

        int weight = 400;
        float stretch = 100;
        bool italic = false;
        var ranges = new uint[4];
        if (os2 is { } o2 && o2.Length >= 64)
        {
            var b = new byte[(int)Math.Min(o2.Length, 86)];
            if (RandomAccess.Read(handle, b, o2.Offset) == b.Length)
            {
                weight = Math.Clamp((int)BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(4)), 1, 1000);
                stretch = WidthPercent(BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(6)));
                italic = (BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(62)) & 1) != 0;
                for (int i = 0; i < 4; i++)
                {
                    ranges[i] = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(42 + (4 * i)));
                }
            }
        }
        else if (head is { } hd && hd.Length >= 46)
        {
            Span<byte> mac = stackalloc byte[2];
            if (RandomAccess.Read(handle, mac, hd.Offset + 44) == 2)
            {
                italic = (BinaryPrimitives.ReadUInt16BigEndian(mac) & 2) != 0;
                weight = (BinaryPrimitives.ReadUInt16BigEndian(mac) & 1) != 0 ? 700 : 400;
            }
        }

        // Some families leave the OS/2 italic bit clear on faces that are italic in every other way (iOS's Helvetica Neue Medium Italic and Thin Italic):
        // the head table's macStyle italic bit, a non-zero post italic angle, or the style name ("Medium Italic") say so. Without them such a face looks
        // like an upright one of the same weight and can be picked for upright text.
        if (!italic && os2 is not null)
        {
            if (head is { } hd2 && hd2.Length >= 46)
            {
                Span<byte> mac = stackalloc byte[2];
                italic = RandomAccess.Read(handle, mac, hd2.Offset + 44) == 2 && (BinaryPrimitives.ReadUInt16BigEndian(mac) & 2) != 0;
            }

            if (!italic && post is { } pt && pt.Length >= 8)
            {
                Span<byte> angle = stackalloc byte[4];
                italic = RandomAccess.Read(handle, angle, pt.Offset + 4) == 4 && BinaryPrimitives.ReadInt32BigEndian(angle) != 0;
            }

            if (!italic)
            {
                var style = names.GetValueOrDefault(17) ?? names.GetValueOrDefault(2);
                italic = style is not null && (style.EndsWith("Italic", StringComparison.OrdinalIgnoreCase) || style.EndsWith("Oblique", StringComparison.OrdinalIgnoreCase));
            }
        }

        return new IndexedFace
        {
            Path = path,
            FaceIndex = index,
            Family = family.Trim(),
            LegacyFamily = !string.IsNullOrWhiteSpace(family16) && !string.IsNullOrWhiteSpace(family1) && !string.Equals(family16, family1, StringComparison.OrdinalIgnoreCase) ? family1!.Trim() : null,
            FullName = names.GetValueOrDefault(4),
            PostScriptName = names.GetValueOrDefault(6),
            Weight = weight,
            Italic = italic,
            Stretch = stretch,
            UnicodeRanges = ranges,
            FileLength = length,
        };
    }

    private static float WidthPercent(int widthClass) => widthClass switch
    {
        1 => 50f,
        2 => 62.5f,
        3 => 75f,
        4 => 87.5f,
        6 => 112.5f,
        7 => 125f,
        8 => 150f,
        9 => 200f,
        _ => 100f,
    };

    /// <summary>Reads the Windows (UTF-16) and Macintosh Roman (ASCII range) strings of the name ids 1, 4, 6 and 16, Windows English first.</summary>
    internal static Dictionary<int, string> ReadNames(ReadOnlySpan<byte> table)
    {
        var result = new Dictionary<int, string>();
        var rank = new Dictionary<int, int>();
        if (table.Length < 6)
        {
            return result;
        }

        int count = BinaryPrimitives.ReadUInt16BigEndian(table[2..]);
        int storage = BinaryPrimitives.ReadUInt16BigEndian(table[4..]);
        for (int i = 0; i < count; i++)
        {
            int p = 6 + (12 * i);
            if (p + 12 > table.Length)
            {
                break;
            }

            int platform = BinaryPrimitives.ReadUInt16BigEndian(table[p..]);
            int language = BinaryPrimitives.ReadUInt16BigEndian(table[(p + 4)..]);
            int id = BinaryPrimitives.ReadUInt16BigEndian(table[(p + 6)..]);
            int len = BinaryPrimitives.ReadUInt16BigEndian(table[(p + 8)..]);
            int off = BinaryPrimitives.ReadUInt16BigEndian(table[(p + 10)..]);
            if (id is not (1 or 2 or 4 or 6 or 16 or 17) || (long)storage + off + len > table.Length)
            {
                continue;
            }

            int r;
            string s;
            var raw = table.Slice(storage + off, len);
            if (platform == 3 || platform == 0)
            {
                r = platform == 3 && language == 0x409 ? 3 : platform == 3 ? 2 : 1;
                s = Encoding.BigEndianUnicode.GetString(raw);
            }
            else if (platform == 1 && language == 0)
            {
                r = 0;
                s = Encoding.Latin1.GetString(raw);
            }
            else
            {
                continue;
            }

            if (!rank.TryGetValue(id, out int old) || r > old)
            {
                rank[id] = r;
                result[id] = s;
            }
        }

        return result;
    }

    /// <summary>Reads a face's <c>cmap</c> table for later lookups; null when it has none a lookup can use.</summary>
    public static byte[]? ReadCmap(IndexedFace face)
    {
        try
        {
            using var handle = File.OpenHandle(face.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = RandomAccess.GetLength(handle);
            long offset = 0;
            if (length >= 12)
            {
                Span<byte> h = stackalloc byte[12];
                RandomAccess.Read(handle, h, 0);
                if (BinaryPrimitives.ReadUInt32BigEndian(h) == 0x74746366)
                {
                    var o = new byte[4];
                    if (RandomAccess.Read(handle, o, 12 + (4L * face.FaceIndex)) < 4)
                    {
                        return null;
                    }

                    offset = BinaryPrimitives.ReadUInt32BigEndian(o);
                }
            }

            if (offset + 12 > length)
            {
                return null;
            }

            Span<byte> hdr = stackalloc byte[12];
            RandomAccess.Read(handle, hdr, offset);
            int numTables = BinaryPrimitives.ReadUInt16BigEndian(hdr[4..]);
            if (numTables == 0 || numTables > MaxTables || offset + 12 + (16L * numTables) > length)
            {
                return null;
            }

            var dir = new byte[16 * numTables];
            if (RandomAccess.Read(handle, dir, offset + 12) < dir.Length)
            {
                return null;
            }

            for (int i = 0; i < numTables; i++)
            {
                var rec = dir.AsSpan(i * 16, 16);
                if (BinaryPrimitives.ReadUInt32BigEndian(rec) != 0x636D6170)
                {
                    continue;
                }

                long o = BinaryPrimitives.ReadUInt32BigEndian(rec[8..]);
                long l = BinaryPrimitives.ReadUInt32BigEndian(rec[12..]);
                if (l < 4 || l > MaxCmapTable || o + l > length)
                {
                    return null;
                }

                var cmap = new byte[l];
                return RandomAccess.Read(handle, cmap, o) == cmap.Length ? cmap : null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
        }

        return null;
    }

    /// <summary>Whether a <c>cmap</c> table maps a code point to a glyph other than .notdef (formats 4 and 12, Unicode subtables).</summary>
    public static bool CmapHas(ReadOnlySpan<byte> cmap, int codePoint)
    {
        if (cmap.Length < 4)
        {
            return false;
        }

        int n = BinaryPrimitives.ReadUInt16BigEndian(cmap[2..]);
        long best12 = -1, best4 = -1;
        for (int i = 0; i < n; i++)
        {
            int p = 4 + (8 * i);
            if (p + 8 > cmap.Length)
            {
                break;
            }

            int platform = BinaryPrimitives.ReadUInt16BigEndian(cmap[p..]);
            int encoding = BinaryPrimitives.ReadUInt16BigEndian(cmap[(p + 2)..]);
            long off = BinaryPrimitives.ReadUInt32BigEndian(cmap[(p + 4)..]);
            bool unicode = platform == 0 || (platform == 3 && encoding is 1 or 10);
            if (!unicode || off + 4 > cmap.Length)
            {
                continue;
            }

            int format = BinaryPrimitives.ReadUInt16BigEndian(cmap[(int)off..]);
            if (format == 12)
            {
                best12 = off;
            }
            else if (format == 4)
            {
                best4 = off;
            }
        }

        if (best12 >= 0)
        {
            return Format12(cmap, (int)best12, codePoint);
        }

        return best4 >= 0 && codePoint <= 0xFFFF && Format4(cmap, (int)best4, codePoint);
    }

    private static bool Format12(ReadOnlySpan<byte> t, int at, int cp)
    {
        if (at + 16 > t.Length)
        {
            return false;
        }

        long groups = BinaryPrimitives.ReadUInt32BigEndian(t[(at + 12)..]);
        long end = at + 16 + (groups * 12);
        if (end > t.Length)
        {
            groups = (t.Length - at - 16) / 12;
        }

        long lo = 0, hi = groups - 1;
        while (lo <= hi)
        {
            long mid = (lo + hi) / 2;
            int g = (int)(at + 16 + (mid * 12));
            uint s = BinaryPrimitives.ReadUInt32BigEndian(t[g..]);
            uint e = BinaryPrimitives.ReadUInt32BigEndian(t[(g + 4)..]);
            if (cp < s)
            {
                hi = mid - 1;
            }
            else if (cp > e)
            {
                lo = mid + 1;
            }
            else
            {
                return BinaryPrimitives.ReadUInt32BigEndian(t[(g + 8)..]) + (uint)(cp - s) != 0;
            }
        }

        return false;
    }

    private static bool Format4(ReadOnlySpan<byte> t, int at, int cp)
    {
        if (at + 14 > t.Length)
        {
            return false;
        }

        int segX2 = BinaryPrimitives.ReadUInt16BigEndian(t[(at + 6)..]);
        int segs = segX2 / 2;
        int endCodes = at + 14;
        int startCodes = endCodes + segX2 + 2;
        int deltas = startCodes + segX2;
        int rangeOffsets = deltas + segX2;
        if (rangeOffsets + segX2 > t.Length)
        {
            return false;
        }

        for (int i = 0; i < segs; i++)
        {
            int end = BinaryPrimitives.ReadUInt16BigEndian(t[(endCodes + (2 * i))..]);
            if (cp > end)
            {
                continue;
            }

            int start = BinaryPrimitives.ReadUInt16BigEndian(t[(startCodes + (2 * i))..]);
            if (cp < start)
            {
                return false;
            }

            int delta = BinaryPrimitives.ReadUInt16BigEndian(t[(deltas + (2 * i))..]);
            int ro = BinaryPrimitives.ReadUInt16BigEndian(t[(rangeOffsets + (2 * i))..]);
            if (ro == 0)
            {
                return ((cp + delta) & 0xFFFF) != 0;
            }

            int gi = rangeOffsets + (2 * i) + ro + (2 * (cp - start));
            if (gi + 2 > t.Length)
            {
                return false;
            }

            int glyph = BinaryPrimitives.ReadUInt16BigEndian(t[gi..]);
            return glyph != 0 && ((glyph + delta) & 0xFFFF) != 0;
        }

        return false;
    }
}
