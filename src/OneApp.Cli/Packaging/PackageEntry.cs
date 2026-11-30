namespace OneApp.Cli.Packaging;

internal enum EntryKind
{
    Directory,
    File,
    Symlink,
}

/// <summary>One thing in a package's file tree. <c>Path</c> is relative, with '/' separators and no leading "./".</summary>
internal sealed record PackageEntry(string Path, EntryKind Kind, UnixFileMode Mode, string? Source = null, byte[]? Data = null, string? Target = null)
{
    public long Length => Kind != EntryKind.File ? 0 : Data?.LongLength ?? new FileInfo(Source!).Length;

    public Stream OpenRead() => Data is not null ? new MemoryStream(Data, writable: false) : System.IO.File.OpenRead(Source!);

    public static PackageEntry Dir(string path) => new(path, EntryKind.Directory, (UnixFileMode)0b111_101_101);

    public static PackageEntry Bytes(string path, byte[] data, UnixFileMode mode = (UnixFileMode)0b110_100_100) => new(path, EntryKind.File, mode, Data: data);

    public static PackageEntry FromFile(string path, string source, UnixFileMode mode) => new(path, EntryKind.File, mode, Source: source);

    public static PackageEntry Link(string path, string target) => new(path, EntryKind.Symlink, (UnixFileMode)0b111_111_111, Target: target);

    /// <summary>The entries plus every parent directory they need, sorted so parents come first.</summary>
    public static List<PackageEntry> WithParents(IEnumerable<PackageEntry> entries)
    {
        var all = new Dictionary<string, PackageEntry>(StringComparer.Ordinal);
        foreach (var e in entries)
        {
            all[e.Path] = e;
        }

        foreach (var path in all.Keys.ToList())
        {
            var i = path.LastIndexOf('/');
            while (i > 0)
            {
                var parent = path[..i];
                if (!all.ContainsKey(parent))
                {
                    all[parent] = Dir(parent);
                }

                i = parent.LastIndexOf('/');
            }
        }

        return all.Values.OrderBy(e => e.Path, StringComparer.Ordinal).ToList();
    }
}
