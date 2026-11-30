using System.Buffers.Binary;
using System.Text;

namespace OneApp.Cli.Packaging;

/// <summary>
/// The shared libraries a 64-bit little-endian ELF file asks the dynamic loader for (<c>DT_NEEDED</c>) and the newest glibc symbol version it
/// uses (<c>DT_VERNEED</c>), read straight from the file as the ELF and System V gABI specifications lay them out. Every read is bounds-checked;
/// a file that is not such an ELF yields null.
/// </summary>
internal sealed record ElfInfo(IReadOnlyList<string> Needed, (int Major, int Minor)? GlibcVersion)
{
    private static ReadOnlySpan<byte> Magic => [0x7f, (byte)'E', (byte)'L', (byte)'F'];

    private const int PtLoad = 1;
    private const int PtDynamic = 2;
    private const long DtNull = 0, DtNeeded = 1, DtStrtab = 5, DtVerneed = 0x6ffffffe, DtVerneedNum = 0x6fffffff;

    public static ElfInfo? Read(string path)
    {
        byte[] file;
        using (var f = File.OpenRead(path))
        {
            if (f.Length < 64 || f.Length > int.MaxValue)
            {
                return null;
            }

            // Only the headers, dynamic section and the tables they point at matter, but those can sit anywhere; files here are tens of MB at most.
            file = new byte[f.Length];
            f.ReadExactly(file);
        }

        return Parse(file);
    }

    internal static ElfInfo? Parse(byte[] data)
    {
        ReadOnlySpan<byte> d = data;
        if (d.Length < 64 || !d[..4].SequenceEqual(Magic) || d[4] != 2 || d[5] != 1)
        {
            return null;
        }

        try
        {
            var phoff = checked((long)BinaryPrimitives.ReadUInt64LittleEndian(d[32..]));
            var phentsize = BinaryPrimitives.ReadUInt16LittleEndian(d[54..]);
            var phnum = BinaryPrimitives.ReadUInt16LittleEndian(d[56..]);
            var loads = new List<(long Vaddr, long Offset, long FileSize)>();
            long dynOffset = -1, dynSize = 0;
            for (var i = 0; i < phnum; i++)
            {
                var p = checked(phoff + (long)i * phentsize);
                var h = Slice(d, p, 56);
                var type = BinaryPrimitives.ReadUInt32LittleEndian(h);
                var offset = checked((long)BinaryPrimitives.ReadUInt64LittleEndian(h[8..]));
                var vaddr = checked((long)BinaryPrimitives.ReadUInt64LittleEndian(h[16..]));
                var filesz = checked((long)BinaryPrimitives.ReadUInt64LittleEndian(h[32..]));
                if (type == PtLoad)
                {
                    loads.Add((vaddr, offset, filesz));
                }
                else if (type == PtDynamic)
                {
                    dynOffset = offset;
                    dynSize = filesz;
                }
            }

            if (dynOffset < 0)
            {
                return new ElfInfo([], null);
            }

            long ToFile(long vaddr)
            {
                foreach (var (v, o, s) in loads)
                {
                    if (vaddr >= v && vaddr < v + s)
                    {
                        return o + (vaddr - v);
                    }
                }

                throw new FormatException("address outside every segment");
            }

            var needed = new List<long>();
            long strtab = 0, verneed = 0, verneedNum = 0;
            for (long o = 0; o + 16 <= dynSize; o += 16)
            {
                var e = Slice(d, dynOffset + o, 16);
                var tag = BinaryPrimitives.ReadInt64LittleEndian(e);
                var val = BinaryPrimitives.ReadInt64LittleEndian(e[8..]);
                if (tag == DtNull)
                {
                    break;
                }

                switch (tag)
                {
                    case DtNeeded: needed.Add(val); break;
                    case DtStrtab: strtab = val; break;
                    case DtVerneed: verneed = val; break;
                    case DtVerneedNum: verneedNum = val; break;
                }
            }

            var strFile = ToFile(strtab);
            string Str(long off)
            {
                var start = checked(strFile + off);
                var rest = data.AsSpan((int)start);
                var end = rest.IndexOf((byte)0);
                return end < 0 ? throw new FormatException("unterminated string") : Encoding.UTF8.GetString(rest[..end]);
            }

            var names = needed.Select(Str).ToList();
            (int, int)? glibc = null;
            if (verneed != 0)
            {
                var at = ToFile(verneed);
                for (long i = 0; i < verneedNum; i++)
                {
                    var vn = Slice(d, at, 16);
                    var cnt = BinaryPrimitives.ReadUInt16LittleEndian(vn[2..]);
                    var aux = BinaryPrimitives.ReadUInt32LittleEndian(vn[8..]);
                    var next = BinaryPrimitives.ReadUInt32LittleEndian(vn[12..]);
                    var axAt = checked(at + aux);
                    for (var j = 0; j < cnt; j++)
                    {
                        var ax = Slice(d, axAt, 16);
                        var name = Str(BinaryPrimitives.ReadUInt32LittleEndian(ax[8..]));
                        if (name.StartsWith("GLIBC_", StringComparison.Ordinal) && TryVersion(name.AsSpan(6), out var v) && (glibc is null || v.CompareTo(glibc.Value) > 0))
                        {
                            glibc = v;
                        }

                        var axNext = BinaryPrimitives.ReadUInt32LittleEndian(ax[12..]);
                        if (axNext == 0)
                        {
                            break;
                        }

                        axAt = checked(axAt + axNext);
                    }

                    if (next == 0)
                    {
                        break;
                    }

                    at = checked(at + next);
                }
            }

            return new ElfInfo(names, glibc);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> d, long offset, int length) =>
        offset < 0 || offset + length > d.Length ? throw new FormatException("outside the file") : d.Slice((int)offset, length);

    // "2.34" -> (2, 34); GLIBC_PRIVATE and the like are not versions.
    private static bool TryVersion(ReadOnlySpan<char> s, out (int Major, int Minor) v)
    {
        v = default;
        var parts = s.ToString().Split('.');
        if (parts.Length < 2 || !int.TryParse(parts[0], out var a) || !int.TryParse(parts[1], out var b))
        {
            return false;
        }

        v = (a, b);
        return true;
    }
}
