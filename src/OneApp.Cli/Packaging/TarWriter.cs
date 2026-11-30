using System.Text;

namespace OneApp.Cli.Packaging;

/// <summary>
/// Writes a POSIX ustar archive, which is what <c>deb(5)</c> asks for inside <c>control.tar</c> and <c>data.tar</c>. Owners are root, paths are
/// written as "./path". A path too long for the 100-byte name field is split across the 155-byte prefix field at a '/'.
/// </summary>
internal sealed class TarWriter(Stream output, long mtime)
{
    private readonly byte[] _header = new byte[512];

    public void Write(PackageEntry e)
    {
        var name = "./" + e.Path + (e.Kind == EntryKind.Directory ? "/" : "");
        var size = e.Kind == EntryKind.File ? e.Length : 0;
        Header(name, e, size);
        output.Write(_header);
        if (size > 0)
        {
            using var s = e.OpenRead();
            var copied = s.CopyToCounted(output);
            if (copied != size)
            {
                throw new CliException("package_failed", $"'{e.Path}' changed size while packaging.", 1);
            }

            var pad = (int)((512 - (size % 512)) % 512);
            output.Write(new byte[pad]);
        }
    }

    /// <summary>The two zero blocks that end an archive.</summary>
    public void Finish() => output.Write(new byte[1024]);

    private void Header(string name, PackageEntry e, long size)
    {
        Array.Clear(_header);
        var bytes = Encoding.UTF8.GetBytes(name);
        string? prefix = null;
        if (bytes.Length > 100)
        {
            // Split at a '/' so the tail fits the name field and the head the prefix field.
            var cut = -1;
            for (var i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] == (byte)'/' && i <= 155 && bytes.Length - i - 1 <= 100 && i + 1 < bytes.Length)
                {
                    cut = i;
                    break;
                }
            }

            if (cut < 0)
            {
                throw new CliException("path_too_long", $"'{name}' is too long for a tar header; shorten the file's folder names.", 2);
            }

            prefix = name[..cut];
            bytes = Encoding.UTF8.GetBytes(name[(cut + 1)..]);
        }

        bytes.CopyTo(_header, 0);
        Octal(_header.AsSpan(100, 8), (long)e.Mode & 0xFFF);
        Octal(_header.AsSpan(108, 8), 0);
        Octal(_header.AsSpan(116, 8), 0);
        Octal(_header.AsSpan(124, 12), size);
        Octal(_header.AsSpan(136, 12), mtime);
        _header.AsSpan(148, 8).Fill((byte)' ');
        _header[156] = e.Kind switch { EntryKind.Directory => (byte)'5', EntryKind.Symlink => (byte)'2', _ => (byte)'0' };
        if (e.Target is not null)
        {
            var t = Encoding.UTF8.GetBytes(e.Target);
            if (t.Length > 100)
            {
                throw new CliException("path_too_long", $"The link target '{e.Target}' is too long.", 2);
            }

            t.CopyTo(_header, 157);
        }

        "ustar\0"u8.CopyTo(_header.AsSpan(257));
        "00"u8.CopyTo(_header.AsSpan(263));
        "root"u8.CopyTo(_header.AsSpan(265));
        "root"u8.CopyTo(_header.AsSpan(297));
        Octal(_header.AsSpan(329, 8), 0);
        Octal(_header.AsSpan(337, 8), 0);
        if (prefix is not null)
        {
            Encoding.UTF8.GetBytes(prefix).CopyTo(_header, 345);
        }

        long sum = 0;
        foreach (var b in _header)
        {
            sum += b;
        }

        // Checksum: six octal digits, a NUL and a space.
        var s = Convert.ToString(sum, 8).PadLeft(6, '0');
        Encoding.ASCII.GetBytes(s).CopyTo(_header, 148);
        _header[154] = 0;
        _header[155] = (byte)' ';
    }

    // Fixed-width octal with a trailing NUL, as the format wants numeric fields.
    private static void Octal(Span<byte> field, long value)
    {
        var s = Convert.ToString(value, 8).PadLeft(field.Length - 1, '0');
        if (s.Length > field.Length - 1)
        {
            throw new CliException("package_failed", "A tar header field overflowed (a file over 8 GiB?).", 1);
        }

        Encoding.ASCII.GetBytes(s).CopyTo(field);
        field[^1] = 0;
    }
}

internal static class StreamExtensions
{
    public static long CopyToCounted(this Stream from, Stream to)
    {
        var buffer = new byte[81920];
        long total = 0;
        int n;
        while ((n = from.Read(buffer)) > 0)
        {
            to.Write(buffer, 0, n);
            total = checked(total + n);
        }

        return total;
    }
}
