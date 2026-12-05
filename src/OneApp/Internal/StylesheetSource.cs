namespace OneApp;

// Where a window's linked style sheets come from: the base address relative hrefs resolve against, and the lookup for the absolute address.
internal sealed class StylesheetSource
{
    // A sheet larger than this is treated as missing, so a page cannot make the app read an unbounded file.
    private const long MaxSheetBytes = 16 * 1024 * 1024;

    private readonly Func<string, byte[]?>? _custom;
    private readonly string? _folder;

    private StylesheetSource(string baseUrl, Func<string, byte[]?>? custom)
    {
        BaseUrl = baseUrl;
        _custom = custom;
        if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && uri.IsFile)
        {
            var path = uri.LocalPath;
            // An address that names a file stands for its folder; one that ends in a separator already is one.
            _folder = Path.GetDirectoryName(path.EndsWith('/') || path.EndsWith('\\') ? path + "x" : path);
        }

        Bytes = Load;
    }

    public string BaseUrl { get; }

    public Func<string, byte[]?> Bytes { get; }

    // The source for one window. With nothing set the default is the running application's folder.
    internal static StylesheetSource For(string? baseUrl, Func<string, byte[]?>? custom) =>
        new(baseUrl ?? new Uri(Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar).AbsoluteUri, custom);

    private byte[]? Load(string address)
    {
        try
        {
            if (_custom is not null)
            {
                return _custom(address);
            }

            return LoadFile(address);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // A sheet that cannot be fetched leaves the page unstyled by it, whatever the reason.
            return null;
        }
    }

    private byte[]? LoadFile(string address)
    {
        if (_folder is null || !Uri.TryCreate(address, UriKind.Absolute, out var uri) || !uri.IsFile)
        {
            return null;
        }

        var full = Path.GetFullPath(uri.LocalPath);
        var root = Path.GetFullPath(_folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!full.StartsWith(root, comparison))
        {
            return null;
        }

        var info = new FileInfo(full);
        return info.Exists && info.Length <= MaxSheetBytes ? File.ReadAllBytes(full) : null;
    }
}
