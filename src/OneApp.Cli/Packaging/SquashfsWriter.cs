using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace OneApp.Cli.Packaging;

/// <summary>
/// Writes a SquashFS 4.0 image (the on-disk format the kernel's squashfs and squashfuse read) holding directories and regular files, all owned by
/// root. Data and metadata are zlib-compressed ("gzip" in the superblock) block by block, and stored as they are when that does not shrink them.
/// There are no fragments, xattrs or export table: each file ends in a short block of its own.
/// </summary>
/// <remarks>
/// Files and directories are written depth first so a directory's listing, which names its children's inode positions, is written after them,
/// and its own inode after the listing. That way every position a record needs is known when the record is written.
/// </remarks>
internal sealed class SquashfsWriter
{
    private const int BlockSize = 1 << 17;
    private const int BlockLog = 17;
    private const int MetaSize = 8192;
    private const uint NoFragment = 0xFFFFFFFF;

    private readonly Stream _out;
    private readonly long _start;
    private readonly uint _mtime;
    private readonly Meta _inodes = new();
    private readonly Meta _dirs = new();

    private SquashfsWriter(Stream output, uint mtime)
    {
        _out = output;
        _start = output.Position;
        _mtime = mtime;
    }

    /// <summary>Writes the image at the stream's current position. The stream must be seekable, since the superblock is written last.</summary>
    public static void Write(Stream output, IReadOnlyList<PackageEntry> entries, uint mtime)
    {
        var w = new SquashfsWriter(output, mtime);
        w.WriteImage(entries);
    }

    private sealed class Node(string name, PackageEntry? entry)
    {
        public string Name { get; } = name;

        public PackageEntry? Entry { get; } = entry;

        public List<Node> Children { get; } = [];

        public uint Number { get; set; }

        public byte[] NameBytes { get; } = Encoding.UTF8.GetBytes(name);
    }

    private readonly record struct Written(uint Block, ushort Offset, uint Number, bool IsDir);

    private void WriteImage(IReadOnlyList<PackageEntry> entries)
    {
        var root = new Node("", null);
        foreach (var e in PackageEntry.WithParents(entries))
        {
            if (e.Kind == EntryKind.Symlink)
            {
                throw new CliException("package_failed", "The AppImage tree has a symbolic link, which the image writer does not support.", 1);
            }

            var node = root;
            var parts = e.Path.Split('/');
            for (var i = 0; i < parts.Length; i++)
            {
                var child = node.Children.FirstOrDefault(c => c.Name == parts[i]);
                if (child is null)
                {
                    child = new Node(parts[i], i == parts.Length - 1 ? e : null);
                    node.Children.Add(child);
                }

                node = child;
            }
        }

        // Names sorted bytewise, as listings must be; numbers handed out in the order records are written (children, then their directory),
        // which leaves the root with the highest number.
        var inodeCount = Number(root, 1) - 1;

        _out.Write(new byte[96]);
        var rootWritten = WriteNode(root, parent: 0, isRoot: true);

        var inodeStart = Pos();
        _inodes.Finish(_out);
        var dirStart = Pos();
        _dirs.Finish(_out);

        // One id (root), in its own metadata block, then the table of block positions the superblock points at.
        var idBlock = Pos();
        var ids = new Meta();
        ids.Write([0, 0, 0, 0]);
        ids.Finish(_out);
        var idTable = Pos();
        Span<byte> index = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(index, (ulong)idBlock);
        _out.Write(index);

        var end = Pos();
        var pad = (int)((4096 - (end % 4096)) % 4096);
        _out.Write(new byte[pad]);
        var total = end + pad;

        var sb = new byte[96];
        BinaryPrimitives.WriteUInt32LittleEndian(sb, 0x73717368);
        BinaryPrimitives.WriteUInt32LittleEndian(sb.AsSpan(4), inodeCount);
        BinaryPrimitives.WriteUInt32LittleEndian(sb.AsSpan(8), _mtime);
        BinaryPrimitives.WriteUInt32LittleEndian(sb.AsSpan(12), BlockSize);
        BinaryPrimitives.WriteUInt32LittleEndian(sb.AsSpan(16), 0); // fragments
        BinaryPrimitives.WriteUInt16LittleEndian(sb.AsSpan(20), 1); // gzip
        BinaryPrimitives.WriteUInt16LittleEndian(sb.AsSpan(22), BlockLog);
        BinaryPrimitives.WriteUInt16LittleEndian(sb.AsSpan(24), 0x0010 | 0x0200); // no fragments, no xattrs
        BinaryPrimitives.WriteUInt16LittleEndian(sb.AsSpan(26), 1); // ids
        BinaryPrimitives.WriteUInt16LittleEndian(sb.AsSpan(28), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(sb.AsSpan(30), 0);
        BinaryPrimitives.WriteUInt64LittleEndian(sb.AsSpan(32), ((ulong)rootWritten.Block << 16) | rootWritten.Offset);
        BinaryPrimitives.WriteUInt64LittleEndian(sb.AsSpan(40), (ulong)end); // the padding is not counted
        BinaryPrimitives.WriteUInt64LittleEndian(sb.AsSpan(48), (ulong)idTable);
        BinaryPrimitives.WriteUInt64LittleEndian(sb.AsSpan(56), ulong.MaxValue); // no xattr table
        BinaryPrimitives.WriteUInt64LittleEndian(sb.AsSpan(64), (ulong)inodeStart);
        BinaryPrimitives.WriteUInt64LittleEndian(sb.AsSpan(72), (ulong)dirStart);
        BinaryPrimitives.WriteUInt64LittleEndian(sb.AsSpan(80), (ulong)idBlock); // fragment table: none, so it only has to point somewhere valid
        BinaryPrimitives.WriteUInt64LittleEndian(sb.AsSpan(88), ulong.MaxValue); // no export table
        _out.Position = _start;
        _out.Write(sb);
        _out.Position = _start + total;
    }

    private long Pos() => _out.Position - _start;

    private Written WriteNode(Node node, uint parent, bool isRoot = false)
    {
        if (node.Entry is { Kind: EntryKind.File } file)
        {
            return WriteFile(node, file);
        }

        var written = new List<(Node Node, Written W)>();
        var self = node.Number;
        foreach (var c in node.Children)
        {
            written.Add((c, WriteNode(c, self)));
        }

        // The directory listing: one header per run of entries whose inodes share a metadata block, at most 256 entries long.
        var listing = new MemoryStream();
        var i = 0;
        while (i < written.Count)
        {
            var first = written[i].W;
            var j = i;
            while (j < written.Count && j - i < 256 && written[j].W.Block == first.Block
                && Math.Abs((long)written[j].W.Number - first.Number) < short.MaxValue)
            {
                j++;
            }

            var header = new byte[12];
            BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)(j - i - 1));
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), first.Block);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), first.Number);
            listing.Write(header);
            for (var k = i; k < j; k++)
            {
                var (n, w) = written[k];
                var entry = new byte[8];
                BinaryPrimitives.WriteUInt16LittleEndian(entry, w.Offset);
                BinaryPrimitives.WriteInt16LittleEndian(entry.AsSpan(2), (short)((long)w.Number - first.Number));
                BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(4), w.IsDir ? (ushort)1 : (ushort)2);
                BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(6), (ushort)(n.NameBytes.Length - 1));
                listing.Write(entry);
                listing.Write(n.NameBytes);
            }

            i = j;
        }

        var (dirBlock, dirOffset) = _dirs.Position;
        _dirs.Write(listing.ToArray());

        var mode = node.Entry is { } e ? (ushort)(e.Mode & (UnixFileMode)0xFFF) : (ushort)0b111_101_101;
        var number = self;
        var inode = new byte[32];
        Common(inode, 1, mode, number);
        BinaryPrimitives.WriteUInt32LittleEndian(inode.AsSpan(16), listing.Length == 0 ? 0 : dirBlock);
        BinaryPrimitives.WriteUInt32LittleEndian(inode.AsSpan(20), (uint)(2 + written.Count(w => w.W.IsDir)));
        BinaryPrimitives.WriteUInt16LittleEndian(inode.AsSpan(24), checked((ushort)(listing.Length + 3)));
        BinaryPrimitives.WriteUInt16LittleEndian(inode.AsSpan(26), listing.Length == 0 ? (ushort)0 : dirOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(inode.AsSpan(28), isRoot ? number + 1 : parent);
        var (block, offset) = _inodes.Position;
        _inodes.Write(inode);
        return new Written(block, offset, number, IsDir: true);
    }

    private static uint Number(Node node, uint next)
    {
        node.Children.Sort((a, b) => a.NameBytes.AsSpan().SequenceCompareTo(b.NameBytes));
        foreach (var c in node.Children)
        {
            next = Number(c, next);
        }

        node.Number = next;
        return next + 1;
    }

    private Written WriteFile(Node node, PackageEntry file)
    {
        var size = file.Length;
        if (size >= uint.MaxValue)
        {
            throw new CliException("package_failed", $"'{file.Path}' is 4 GiB or more, which the image writer does not support.", 1);
        }

        var startBlock = Pos();
        if (startBlock > uint.MaxValue)
        {
            throw new CliException("package_failed", "The image would pass 4 GiB, which the writer does not support.", 1);
        }

        var sizes = new List<uint>();
        var buffer = new byte[BlockSize];
        using (var s = file.OpenRead())
        {
            int n;
            while ((n = ReadBlock(s, buffer)) > 0)
            {
                var compressed = Compress(buffer.AsSpan(0, n));
                if (compressed is not null)
                {
                    _out.Write(compressed);
                    sizes.Add((uint)compressed.Length);
                }
                else
                {
                    _out.Write(buffer, 0, n);
                    sizes.Add((uint)n | (1u << 24));
                }
            }
        }

        var number = node.Number;
        var inode = new byte[32 + 4 * sizes.Count];
        Common(inode, 2, (ushort)(file.Mode & (UnixFileMode)0xFFF), number);
        BinaryPrimitives.WriteUInt32LittleEndian(inode.AsSpan(16), sizes.Count == 0 ? 0 : (uint)startBlock);
        BinaryPrimitives.WriteUInt32LittleEndian(inode.AsSpan(20), NoFragment);
        BinaryPrimitives.WriteUInt32LittleEndian(inode.AsSpan(24), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(inode.AsSpan(28), (uint)size);
        for (var i = 0; i < sizes.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(inode.AsSpan(32 + 4 * i), sizes[i]);
        }

        var (block, offset) = _inodes.Position;
        _inodes.Write(inode);
        return new Written(block, offset, number, IsDir: false);
    }

    private static int ReadBlock(Stream s, byte[] buffer)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = s.Read(buffer, total, buffer.Length - total);
            if (n == 0)
            {
                break;
            }

            total += n;
        }

        return total;
    }

    private void Common(byte[] inode, ushort type, ushort mode, uint number)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(inode, type);
        BinaryPrimitives.WriteUInt16LittleEndian(inode.AsSpan(2), mode);
        BinaryPrimitives.WriteUInt32LittleEndian(inode.AsSpan(8), _mtime);
        BinaryPrimitives.WriteUInt32LittleEndian(inode.AsSpan(12), number);
    }

    // zlib stream, or null when it is not smaller than the input.
    private static byte[]? Compress(ReadOnlySpan<byte> data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(data);
        }

        return ms.Length < data.Length ? ms.ToArray() : null;
    }

    /// <summary>A metadata table: bytes cut into 8 KiB blocks, each with a 2-byte length header, compressed when that helps.</summary>
    private sealed class Meta
    {
        private readonly List<byte[]> _blocks = [];
        private long _size;
        private readonly byte[] _buf = new byte[MetaSize];
        private int _len;

        /// <summary>Where the next byte lands: the table-relative position of its block, and its offset inside the block when uncompressed.</summary>
        public (uint Block, ushort Offset) Position => ((uint)_size, (ushort)_len);

        public void Write(ReadOnlySpan<byte> data)
        {
            while (data.Length > 0)
            {
                var n = Math.Min(MetaSize - _len, data.Length);
                data[..n].CopyTo(_buf.AsSpan(_len));
                _len += n;
                data = data[n..];
                if (_len == MetaSize)
                {
                    Flush();
                }
            }
        }

        public void Finish(Stream output)
        {
            if (_len > 0)
            {
                Flush();
            }

            foreach (var b in _blocks)
            {
                output.Write(b);
            }
        }

        private void Flush()
        {
            var compressed = Compress(_buf.AsSpan(0, _len));
            var body = compressed ?? _buf.AsSpan(0, _len).ToArray();
            var block = new byte[2 + body.Length];
            BinaryPrimitives.WriteUInt16LittleEndian(block, compressed is not null ? (ushort)body.Length : (ushort)(_len | 0x8000));
            body.CopyTo(block, 2);
            _blocks.Add(block);
            _size += block.Length;
            _len = 0;
        }
    }
}
