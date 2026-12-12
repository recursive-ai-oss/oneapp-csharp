using System.Buffers.Binary;
using System.Text;
using OneApp.Rendering;

namespace OneApp.Tests;

/// <summary>Builds small TrueType fonts for tests: every covered character is an empty glyph with the same advance, so widths show which font drew.</summary>
internal static class TestFonts
{
    internal sealed record Spec(string Family, (int Start, int End)[] Ranges, int Weight = 400, int Advance = 1000, bool Italic = false, string? LegacyFamily = null, bool HeadItalicOnly = false, string? StyleName = null);

    /// <summary>One font, as a standalone file.</summary>
    public static byte[] Font(Spec spec) => Build(spec, 0);

    /// <summary>A collection holding the fonts, in order.</summary>
    public static byte[] Collection(params Spec[] specs)
    {
        int pos = 12 + (4 * specs.Length);
        var parts = new List<byte[]>();
        var offsets = new List<int>();
        foreach (var spec in specs)
        {
            offsets.Add(pos);
            var font = Build(spec, pos);
            parts.Add(font);
            pos += font.Length;
        }

        var file = new byte[pos];
        "ttcf"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8), (uint)specs.Length);
        for (int i = 0; i < specs.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(12 + (4 * i)), (uint)offsets[i]);
            parts[i].CopyTo(file, offsets[i]);
        }

        return file;
    }

    private static byte[] Build(Spec spec, int baseOffset)
    {
        var codePoints = new List<int>();
        foreach (var (s, e) in spec.Ranges)
        {
            for (int c = s; c <= e; c++)
            {
                codePoints.Add(c);
            }
        }

        int numGlyphs = 1 + codePoints.Count;
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["OS/2"] = Os2(spec),
            ["cmap"] = Cmap(spec),
            ["glyf"] = new byte[4],
            ["head"] = Head(spec),
            ["hhea"] = Hhea(numGlyphs, spec.Advance),
            ["hmtx"] = Hmtx(numGlyphs, spec.Advance),
            ["loca"] = new byte[2 * (numGlyphs + 1)],
            ["maxp"] = Maxp(numGlyphs),
            ["name"] = Name(spec),
            ["post"] = Post(),
        };

        int dir = 12 + (16 * tables.Count);
        int size = dir;
        foreach (var t in tables.Values)
        {
            size += (t.Length + 3) & ~3;
        }

        var f = new byte[size];
        BinaryPrimitives.WriteUInt32BigEndian(f, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(f.AsSpan(4), (ushort)tables.Count);
        int at = dir;
        int i = 0;
        foreach (var (tag, data) in tables)
        {
            int rec = 12 + (16 * i++);
            Encoding.ASCII.GetBytes(tag, f.AsSpan(rec));
            BinaryPrimitives.WriteUInt32BigEndian(f.AsSpan(rec + 8), (uint)(baseOffset + at));
            BinaryPrimitives.WriteUInt32BigEndian(f.AsSpan(rec + 12), (uint)data.Length);
            data.CopyTo(f, at);
            at += (data.Length + 3) & ~3;
        }

        return f;
    }

    private static byte[] Head(Spec spec)
    {
        var b = new byte[54];
        BinaryPrimitives.WriteUInt32BigEndian(b, 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(12), 0x5F0F3CF5);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(18), 1000);
        BinaryPrimitives.WriteInt16BigEndian(b.AsSpan(38), -200);
        BinaryPrimitives.WriteInt16BigEndian(b.AsSpan(40), 1000);
        BinaryPrimitives.WriteInt16BigEndian(b.AsSpan(42), 800);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(44), (ushort)(spec.Italic || spec.HeadItalicOnly ? 2 : 0));
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(46), 8);
        return b;
    }

    private static byte[] Hhea(int numGlyphs, int advance)
    {
        var b = new byte[36];
        BinaryPrimitives.WriteUInt32BigEndian(b, 0x00010000);
        BinaryPrimitives.WriteInt16BigEndian(b.AsSpan(4), 800);
        BinaryPrimitives.WriteInt16BigEndian(b.AsSpan(6), -200);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(10), (ushort)advance);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(34), (ushort)numGlyphs);
        return b;
    }

    private static byte[] Hmtx(int numGlyphs, int advance)
    {
        var b = new byte[4 * numGlyphs];
        for (int g = 0; g < numGlyphs; g++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(4 * g), (ushort)advance);
        }

        return b;
    }

    private static byte[] Maxp(int numGlyphs)
    {
        var b = new byte[32];
        BinaryPrimitives.WriteUInt32BigEndian(b, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(4), (ushort)numGlyphs);
        return b;
    }

    private static byte[] Post()
    {
        var b = new byte[32];
        BinaryPrimitives.WriteUInt32BigEndian(b, 0x00030000);
        return b;
    }

    private static byte[] Cmap(Spec spec)
    {
        int groups = spec.Ranges.Length;
        int subLen = 16 + (12 * groups);
        var b = new byte[4 + 8 + subLen];
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(4), 3);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(6), 10);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(8), 12);
        var s = b.AsSpan(12);
        BinaryPrimitives.WriteUInt16BigEndian(s, 12);
        BinaryPrimitives.WriteUInt32BigEndian(s[4..], (uint)subLen);
        BinaryPrimitives.WriteUInt32BigEndian(s[12..], (uint)groups);
        uint glyph = 1;
        for (int i = 0; i < groups; i++)
        {
            var (start, end) = spec.Ranges[i];
            BinaryPrimitives.WriteUInt32BigEndian(s[(16 + (12 * i))..], (uint)start);
            BinaryPrimitives.WriteUInt32BigEndian(s[(20 + (12 * i))..], (uint)end);
            BinaryPrimitives.WriteUInt32BigEndian(s[(24 + (12 * i))..], glyph);
            glyph += (uint)(end - start + 1);
        }

        return b;
    }

    private static byte[] Os2(Spec spec)
    {
        var b = new byte[86];
        BinaryPrimitives.WriteUInt16BigEndian(b, 1);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(4), (ushort)spec.Weight);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(6), 5);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(62), (ushort)(spec.Italic ? 1 : 0x40));
        var bits = new uint[4];
        foreach (var (s, e) in spec.Ranges)
        {
            foreach (var cp in new[] { s, (s + e) / 2, e })
            {
                int bit = ScriptFallback.UnicodeRangeBit(cp);
                if (bit >= 0)
                {
                    bits[bit / 32] |= 1u << (bit % 32);
                }
            }
        }

        for (int i = 0; i < 4; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(42 + (4 * i)), bits[i]);
        }

        return b;
    }

    private static byte[] Name(Spec spec)
    {
        var records = new List<(int Id, string Value)>
        {
            (1, spec.LegacyFamily ?? spec.Family),
            (2, spec.StyleName ?? "Regular"),
            (4, spec.Family + (spec.Weight == 400 ? string.Empty : " " + spec.Weight)),
            (6, spec.Family.Replace(" ", string.Empty) + "-" + spec.Weight),
        };
        if (spec.LegacyFamily is not null)
        {
            records.Add((16, spec.Family));
        }

        records.Sort((a, c) => a.Id.CompareTo(c.Id));
        var strings = new MemoryStream();
        var table = new MemoryStream();
        var header = new byte[6];
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2), (ushort)records.Count);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), (ushort)(6 + (12 * records.Count)));
        table.Write(header);
        foreach (var (id, value) in records)
        {
            var data = Encoding.BigEndianUnicode.GetBytes(value);
            var rec = new byte[12];
            BinaryPrimitives.WriteUInt16BigEndian(rec, 3);
            BinaryPrimitives.WriteUInt16BigEndian(rec.AsSpan(2), 1);
            BinaryPrimitives.WriteUInt16BigEndian(rec.AsSpan(4), 0x409);
            BinaryPrimitives.WriteUInt16BigEndian(rec.AsSpan(6), (ushort)id);
            BinaryPrimitives.WriteUInt16BigEndian(rec.AsSpan(8), (ushort)data.Length);
            BinaryPrimitives.WriteUInt16BigEndian(rec.AsSpan(10), (ushort)strings.Length);
            table.Write(rec);
            strings.Write(data);
        }

        table.Write(strings.ToArray());
        return table.ToArray();
    }
}
