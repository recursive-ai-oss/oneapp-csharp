using OneRender.Style;
using OneRender.Text;

namespace OneApp.Rendering;

/// <summary>
/// The fonts installed on the system, as the text engine's installed-font provider. The font folders are read once, on first use, and only
/// each face's names, weight and coverage bits are kept; a face's bytes are read when text first uses it. Members take a lock, so the
/// harness may ask what a character would use while the page draws.
/// </summary>
internal sealed class SystemFontIndex : ISystemFontProvider
{
    private const int MaxFiles = 20000;
    private const int MaxCmaps = 24;

    private static readonly string[] s_androidConfigs = ["/system/etc/fonts.xml", "/system/etc/font_fallback.xml"];

    private readonly object _gate = new();
    private readonly IReadOnlyList<string> _folders;
    private readonly string? _androidFontsXml;
    private readonly string? _configHome;
    private bool _scanned;
    private readonly List<IndexedFace> _all = [];
    private readonly Dictionary<string, List<IndexedFace>> _byFamily = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IndexedFace> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<IndexedFace, SystemFontFace> _faces = [];
    private readonly Dictionary<string, WeakReference<byte[]>> _files = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Path, int Index), byte[]?> _cmaps = [];
    private readonly Dictionary<string, IndexedFace?> _lastGood = [];
    private List<(string[] Languages, string[] Files)>? _androidFallbacks;
    private (string? Ui, string? Mono) _desktop;

    /// <summary>Creates an index over font folders; nothing is read yet.</summary>
    /// <param name="folders">The folders to search, recursively.</param>
    /// <param name="androidFontsXml">The Android font configuration whose fallback order is used, or null.</param>
    /// <param name="configHome">The user's configuration folder, read for the desktop's chosen interface and fixed-width fonts, or null.</param>
    public SystemFontIndex(IReadOnlyList<string> folders, string? androidFontsXml = null, string? configHome = null)
    {
        _folders = folders;
        _androidFontsXml = androidFontsXml;
        _configHome = configHome;
    }

    /// <summary>The index of this platform's own font folders.</summary>
    public static SystemFontIndex ForThisPlatform()
    {
        string? xml = null;
        if (OperatingSystem.IsAndroid())
        {
            xml = s_androidConfigs.FirstOrDefault(File.Exists);
        }

        string? config = null;
        if (OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid())
        {
            config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        }

        return new SystemFontIndex(FontFolders.ForThisPlatform(), xml, config);
    }

    /// <summary>The number of faces found. Reads the folders if they have not been read.</summary>
    public int FaceCount
    {
        get
        {
            lock (_gate)
            {
                Scan();
                return _all.Count;
            }
        }
    }

    /// <summary>Every installed family name, for tests and diagnostics.</summary>
    public IReadOnlyList<string> Families()
    {
        lock (_gate)
        {
            Scan();
            return [.. _byFamily.Keys.Order(StringComparer.OrdinalIgnoreCase)];
        }
    }

    private void Scan()
    {
        if (_scanned)
        {
            return;
        }

        _scanned = true;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 8, ReturnSpecialDirectories = false };
        foreach (var folder in _folders)
        {
            try
            {
                if (!Directory.Exists(folder))
                {
                    continue;
                }

                foreach (var file in Directory.EnumerateFiles(folder, "*", options))
                {
                    if (seen.Count >= MaxFiles)
                    {
                        break;
                    }

                    if (!SfntFile.IsFontFile(file) || !seen.Add(file))
                    {
                        continue;
                    }

                    foreach (var face in SfntFile.ReadFaces(file))
                    {
                        Add(face);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A folder that fails halfway keeps what was read.
            }
        }

        if (_androidFontsXml is not null)
        {
            _androidFallbacks = FontFolders.ReadAndroidFallbacks(_androidFontsXml);
        }

        if (_configHome is not null)
        {
            _desktop = FontFolders.ReadDesktopFonts(_configHome);
        }
    }

    private void Add(IndexedFace face)
    {
        _all.Add(face);
        AddFamily(face.Family, face);
        if (face.LegacyFamily is not null)
        {
            AddFamily(face.LegacyFamily, face);
        }

        if (!string.IsNullOrWhiteSpace(face.FullName))
        {
            _byName.TryAdd(face.FullName.Trim(), face);
        }

        if (!string.IsNullOrWhiteSpace(face.PostScriptName))
        {
            _byName.TryAdd(face.PostScriptName.Trim(), face);
        }
    }

    private void AddFamily(string family, IndexedFace face)
    {
        if (!_byFamily.TryGetValue(family, out var list))
        {
            _byFamily[family] = list = [];
        }

        list.Add(face);
    }

    private SystemFontFace DescribeFace(IndexedFace f)
    {
        // The engine remembers fallback faces by reference, so one object stands for each face.
        if (!_faces.TryGetValue(f, out var sf))
        {
            var path = f.Path;
            sf = new SystemFontFace(f.Family, f.Weight, f.Italic ? FontStyleKind.Italic : FontStyleKind.Normal, f.Stretch, f.FullName, f.PostScriptName, () => ReadFile(path), f.FaceIndex) { FileKey = path };
            _faces[f] = sf;
        }

        return sf;
    }

    // The faces of a collection share one file, so its bytes are read once however many of its faces the text uses.
    private byte[]? ReadFile(string path)
    {
        lock (_gate)
        {
            if (_files.TryGetValue(path, out var cached) && cached.TryGetTarget(out var bytes))
            {
                return bytes;
            }
        }

        try
        {
            var read = File.ReadAllBytes(path);
            lock (_gate)
            {
                _files[path] = new WeakReference<byte[]>(read);
            }

            return read;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<SystemFontFace> GetFaces(string family)
    {
        lock (_gate)
        {
            Scan();
            if (!_byFamily.TryGetValue(family.Trim(), out var list))
            {
                return [];
            }

            return [.. list.Select(DescribeFace)];
        }
    }

    /// <inheritdoc />
    public SystemFontFace? FindByName(string name)
    {
        lock (_gate)
        {
            Scan();
            return _byName.TryGetValue(name.Trim(), out var f) ? DescribeFace(f) : null;
        }
    }

    /// <inheritdoc />
    public SystemFontFace? FindFallback(int codePoint) => FindFallback(codePoint, null);

    /// <inheritdoc />
    public SystemFontFace? FindFallback(int codePoint, string? language)
    {
        lock (_gate)
        {
            Scan();
            var f = Choose(codePoint, language);
            return f is null ? null : DescribeFace(f);
        }
    }

    /// <summary>The installed family a generic keyword stands for here, or null when none of the platform's candidates is installed.</summary>
    /// <param name="keyword">A generic family keyword such as <c>system-ui</c>, <c>ui-monospace</c> or <c>emoji</c>.</param>
    public string? GenericFamily(string keyword)
    {
        lock (_gate)
        {
            Scan();
            foreach (var name in GenericCandidates(keyword.ToLowerInvariant()))
            {
                if (_byFamily.TryGetValue(name, out var list))
                {
                    return list[0].Family.Equals(name, StringComparison.OrdinalIgnoreCase) ? list[0].Family : name;
                }
            }

            return null;
        }
    }

    private IEnumerable<string> GenericCandidates(string keyword)
    {
        switch (keyword)
        {
            case "system-ui" or "ui-sans-serif":
                if (_desktop.Ui is not null)
                {
                    yield return _desktop.Ui;
                }

                foreach (var n in OperatingSystem.IsWindows() ? new[] { "Segoe UI Variable", "Segoe UI" }
                    : OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() ? [".SF NS", "SF Pro", "SF Pro Text", "Helvetica Neue", "Helvetica"]
                    : OperatingSystem.IsAndroid() ? ["Roboto", "Noto Sans"]
                    : ["Cantarell", "Noto Sans", "Ubuntu", "Inter", "DejaVu Sans"])
                {
                    yield return n;
                }

                break;
            case "ui-serif":
                foreach (var n in OperatingSystem.IsWindows() ? new[] { "Cambria", "Times New Roman" }
                    : OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() ? ["New York", "Times New Roman", "Times"]
                    : OperatingSystem.IsAndroid() ? ["Noto Serif", "Droid Serif"]
                    : ["Noto Serif", "DejaVu Serif"])
                {
                    yield return n;
                }

                break;
            case "ui-monospace":
                if (_desktop.Mono is not null)
                {
                    yield return _desktop.Mono;
                }

                foreach (var n in OperatingSystem.IsWindows() ? new[] { "Cascadia Mono", "Consolas", "Courier New" }
                    : OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() ? ["SF Mono", "Menlo", "Monaco", "Courier New"]
                    : OperatingSystem.IsAndroid() ? ["Droid Sans Mono", "Cutive Mono"]
                    : ["Noto Sans Mono", "DejaVu Sans Mono", "Hack", "Ubuntu Mono"])
                {
                    yield return n;
                }

                break;
            case "emoji":
                foreach (var n in ScriptFallback.Families(FallbackScript.Emoji, null))
                {
                    yield return n;
                }

                break;
            case "math":
                foreach (var n in ScriptFallback.Families(FallbackScript.Math, null))
                {
                    yield return n;
                }

                break;
            case "fangsong":
                foreach (var n in new[] { "FangSong", "STFangsong", "Noto Serif CJK SC", "Noto Serif SC", "AR PL UKai CN" })
                {
                    yield return n;
                }

                break;
        }
    }

    private IndexedFace? Choose(int cp, string? language)
    {
        var script = ScriptFallback.ScriptOf(cp);
        string? han = script is FallbackScript.Han or FallbackScript.Kana or FallbackScript.Hangul ? ScriptFallback.HanLanguage(language, script) : null;
        string key = (han ?? script.ToString()) + (_androidFallbacks is not null ? "|" + language : string.Empty);

        if (_lastGood.TryGetValue(key, out var last) && last is not null && Covers(last, cp))
        {
            return last;
        }

        IndexedFace? found = null;
        if (_androidFallbacks is not null)
        {
            found = FromAndroidOrder(cp, language, han);
        }

        if (found is null)
        {
            foreach (var name in ScriptFallback.Families(script, han))
            {
                if (_byFamily.TryGetValue(name, out var list) && Best(list, cp) is { } f)
                {
                    found = f;
                    break;
                }
            }
        }

        found ??= BySearch(cp, script);
        _lastGood[key] = found;
        return found;
    }

    private IndexedFace? FromAndroidOrder(int cp, string? language, string? han)
    {
        string primary = (han ?? language ?? string.Empty).ToLowerInvariant();
        bool Matches(string[] langs) => primary.Length > 0 && langs.Any(l =>
            l.Equals(primary, StringComparison.OrdinalIgnoreCase)
            || (han is "zh-Hans" or "zh-Hant" or "zh-HK" && l.StartsWith("zh-", StringComparison.OrdinalIgnoreCase) && l.EndsWith(han[3..], StringComparison.OrdinalIgnoreCase))
            || (han is "ja" or "ko" && l.StartsWith(han, StringComparison.OrdinalIgnoreCase))
            || (han is null && primary.Length >= 2 && l.StartsWith(primary[..2], StringComparison.OrdinalIgnoreCase)));

        foreach (var matchedPass in new[] { true, false })
        {
            foreach (var (langs, files) in _androidFallbacks!)
            {
                // Language-matched families first, then the rest in the configuration's order.
                if (matchedPass != (langs.Length > 0 && Matches(langs)))
                {
                    continue;
                }

                foreach (var file in files)
                {
                    var candidates = _all.Where(f => Path.GetFileName(f.Path).Equals(file, StringComparison.Ordinal)).ToList();
                    if (Best(candidates, cp) is { } f)
                    {
                        return f;
                    }
                }
            }
        }

        return null;
    }

    private IndexedFace? BySearch(int cp, FallbackScript script)
    {
        int bit = ScriptFallback.UnicodeRangeBit(cp);
        if (bit < 0 && script == FallbackScript.Other)
        {
            return null;
        }

        IndexedFace? best = null;
        int bestScore = int.MaxValue;
        foreach (var f in _all)
        {
            bool claims = bit >= 0 && (f.UnicodeRanges[bit / 32] & (1u << (bit % 32))) != 0;
            if (!claims)
            {
                continue;
            }

            // Prefer regular, upright, normal-width faces of non-mono families, then a short name for a stable pick.
            int score = (Math.Abs(f.Weight - 400) / 100 * 10) + (f.Italic ? 50 : 0) + (f.Stretch != 100 ? 30 : 0) + (f.Family.Contains("Mono", StringComparison.OrdinalIgnoreCase) ? 20 : 0) + Math.Min(f.Family.Length, 9);
            if (score >= bestScore || !Covers(f, cp))
            {
                continue;
            }

            best = f;
            bestScore = score;
        }

        return best;
    }

    private IndexedFace? Best(List<IndexedFace> list, int cp)
    {
        IndexedFace? best = null;
        int bestScore = int.MaxValue;
        foreach (var f in list)
        {
            int score = (Math.Abs(f.Weight - 400) / 100 * 10) + (f.Italic ? 50 : 0) + (f.Stretch != 100 ? 30 : 0);
            if (score < bestScore && Covers(f, cp))
            {
                best = f;
                bestScore = score;
            }
        }

        return best;
    }

    private bool Covers(IndexedFace f, int cp)
    {
        var key = (f.Path, f.FaceIndex);
        if (!_cmaps.TryGetValue(key, out var cmap))
        {
            if (_cmaps.Count >= MaxCmaps)
            {
                _cmaps.Clear();
            }

            _cmaps[key] = cmap = SfntFile.ReadCmap(f);
        }

        return cmap is not null && SfntFile.CmapHas(cmap, cp);
    }

    /// <summary>Which installed face would draw a character no listed family has, for diagnostics.</summary>
    /// <param name="codePoint">The Unicode scalar value.</param>
    /// <param name="language">The text's language tag, or null.</param>
    /// <returns>The family, file name and face index, or null when no installed font covers it.</returns>
    public (string Family, string File, int FaceIndex)? Describe(int codePoint, string? language)
    {
        lock (_gate)
        {
            Scan();
            var f = Choose(codePoint, language);
            return f is null ? null : (f.Family, Path.GetFileName(f.Path), f.FaceIndex);
        }
    }

    /// <summary>
    /// Loads the installed colour emoji font for registering with the page fonts, when the platform has one and its file is small enough to read at start.
    /// A collection such as Apple Color Emoji (about 190 MB) is too large to keep in memory for apps that never draw an emoji; it stays on the lazy
    /// fallback path, which loads it the first time an emoji needs it.
    /// </summary>
    /// <param name="maxBytes">The largest file read.</param>
    /// <returns>The face and its family, or null when there is no colour emoji font, it is too large, or it cannot be read.</returns>
    public (OneFont.FontFace Face, string Family)? LoadColourEmoji(long maxBytes)
    {
        string path;
        int faceIndex;
        string family;
        lock (_gate)
        {
            Scan();
            var f = Choose(0x1F600, null);
            if (f is null)
            {
                return null;
            }

            (path, faceIndex, family) = (f.Path, f.FaceIndex, f.Family);
        }

        try
        {
            if (new FileInfo(path).Length > maxBytes)
            {
                return null;
            }

            var bytes = ReadFile(path);
            return bytes is null ? null : (OneFont.FontFace.Load(bytes, faceIndex), family);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OneFont.FontFormatException)
        {
            return null;
        }
    }
}
