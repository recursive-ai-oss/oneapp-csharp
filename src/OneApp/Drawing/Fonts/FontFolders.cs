namespace OneApp.Rendering;

/// <summary>Where the operating system keeps its fonts, found from its documented locations and configuration; read as data, nothing is run.</summary>
internal static class FontFolders
{
    private const int MaxIncludeDepth = 8;
    private const int MaxFolders = 256;

    /// <summary>The font folders of the running platform.</summary>
    public static List<string> ForThisPlatform()
    {
        var folders = new List<string>();
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            Add(folders, Environment.GetFolderPath(Environment.SpecialFolder.Fonts));
            var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (!string.IsNullOrEmpty(local))
            {
                Add(folders, Path.Combine(local, "Microsoft", "Windows", "Fonts"));
            }
        }
        else if (OperatingSystem.IsAndroid())
        {
            foreach (var dir in new[] { "/system/fonts", "/product/fonts", "/vendor/fonts", "/system_ext/fonts" })
            {
                Add(folders, dir);
            }
        }
        else if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS())
        {
            foreach (var dir in new[] { "/System/Library/Fonts", "/System/Library/Fonts/Supplemental", "/System/Library/Fonts/Core", "/System/Library/Fonts/CoreAddition", "/System/Library/Fonts/LanguageSupport", "/System/Library/Fonts/CoreUI", "/Library/Fonts" })
            {
                Add(folders, dir);
            }

            if (!string.IsNullOrEmpty(home))
            {
                Add(folders, Path.Combine(home, "Library", "Fonts"));
            }

            // Newer macOS keeps some of its system fonts in downloaded font assets.
            try
            {
                const string assets = "/System/Library/AssetsV2";
                if (Directory.Exists(assets))
                {
                    foreach (var dir in Directory.EnumerateDirectories(assets, "com_apple_MobileAsset_Font*"))
                    {
                        Add(folders, dir);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
        else
        {
            LinuxFolders(folders, home);
        }

        return folders;
    }

    private static void Add(List<string> folders, string? dir)
    {
        if (!string.IsNullOrWhiteSpace(dir) && folders.Count < MaxFolders && !folders.Contains(dir, StringComparer.Ordinal) && Directory.Exists(dir))
        {
            folders.Add(dir);
        }
    }

    private static void LinuxFolders(List<string> folders, string home)
    {
        string xdgData = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } d ? d : Path.Combine(home, ".local", "share");
        var seenFiles = new HashSet<string>(StringComparer.Ordinal);
        var configured = new List<string>();
        string? file = Environment.GetEnvironmentVariable("FONTCONFIG_FILE");
        if (string.IsNullOrEmpty(file))
        {
            string path = Environment.GetEnvironmentVariable("FONTCONFIG_PATH") is { Length: > 0 } p ? p : "/etc/fonts";
            file = Path.Combine(path, "fonts.conf");
        }

        ParseConfig(file, configured, xdgData, home, seenFiles, 0);
        foreach (var dir in configured)
        {
            Add(folders, dir);
        }

        // The XDG data directories name font folders too, and a bare system still has the conventional ones.
        Add(folders, Path.Combine(xdgData, "fonts"));
        var dirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        foreach (var entry in string.IsNullOrEmpty(dirs) ? ["/usr/local/share", "/usr/share"] : dirs.Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            Add(folders, Path.Combine(entry, "fonts"));
        }

        Add(folders, Path.Combine(home, ".fonts"));
    }

    /// <summary>
    /// Reads the <c>&lt;dir&gt;</c> and <c>&lt;include&gt;</c> elements of a fontconfig file (an XML configuration format), following includes.
    /// Matching rules and aliases in the file are ignored.
    /// </summary>
    internal static void ParseConfig(string file, List<string> dirs, string xdgData, string home, HashSet<string> seen, int depth)
    {
        if (depth > MaxIncludeDepth || !seen.Add(file) || !File.Exists(file))
        {
            return;
        }

        var tokens = TinyXml.ReadFile(file);
        string baseDir = Path.GetDirectoryName(file) ?? "/";
        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            var t = tokens[i];
            if (t.Kind != TinyXml.Kind.Start || (t.Name != "dir" && t.Name != "include") || t.SelfClosing || tokens[i + 1].Kind != TinyXml.Kind.Text)
            {
                continue;
            }

            string text = tokens[i + 1].Name.Trim();
            t.Attributes.TryGetValue("prefix", out var prefix);
            string full = Resolve(text, prefix, xdgData, home, baseDir);
            if (t.Name == "dir")
            {
                dirs.Add(full);
            }
            else if (Directory.Exists(full))
            {
                string[] files;
                try
                {
                    files = Directory.GetFiles(full, "*.conf");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                Array.Sort(files, StringComparer.Ordinal);
                foreach (var f in files)
                {
                    ParseConfig(f, dirs, xdgData, home, seen, depth + 1);
                }
            }
            else
            {
                ParseConfig(full, dirs, xdgData, home, seen, depth + 1);
            }
        }
    }

    private static string Resolve(string text, string? prefix, string xdgData, string home, string baseDir)
    {
        if (text.StartsWith('~'))
        {
            return Path.Combine(home, text.TrimStart('~').TrimStart('/'));
        }

        if (prefix == "xdg")
        {
            return Path.Combine(xdgData, text);
        }

        return Path.IsPathRooted(text) ? text : Path.Combine(baseDir, text);
    }

    /// <summary>
    /// The families the Android font configuration (<c>fonts.xml</c>) lists as fallbacks, in its order, each with the languages it is for
    /// (empty for any) and its files.
    /// </summary>
    internal static List<(string[] Languages, string[] Files)> ReadAndroidFallbacks(string xmlPath)
    {
        var result = new List<(string[], string[])>();
        string[] langs = [];
        List<string>? files = null;
        bool inFallback = false;
        var tokens = TinyXml.ReadFile(xmlPath);
        for (int i = 0; i < tokens.Count; i++)
        {
            var t = tokens[i];
            if (t.Kind == TinyXml.Kind.Start && t.Name == "family")
            {
                t.Attributes.TryGetValue("name", out var name);
                t.Attributes.TryGetValue("lang", out var lang);
                inFallback = string.IsNullOrEmpty(name) && !t.SelfClosing;
                langs = (lang ?? string.Empty).Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
                files = [];
            }
            else if (inFallback && t.Kind == TinyXml.Kind.Start && t.Name == "font" && !t.SelfClosing && i + 1 < tokens.Count && tokens[i + 1].Kind == TinyXml.Kind.Text)
            {
                // The file name is the element's first text; the element may also hold <axis> children.
                string file = tokens[i + 1].Name.Trim();
                if (file.Length > 0 && !file.Contains('/') && !file.Contains('\\'))
                {
                    files!.Add(file);
                }
            }
            else if (t.Kind == TinyXml.Kind.End && t.Name == "family")
            {
                if (inFallback && files is { Count: > 0 })
                {
                    result.Add((langs, [.. files]));
                }

                inFallback = false;
            }
        }

        return result;
    }

    /// <summary>
    /// The font family names a desktop's own settings files give for the interface and the fixed-width font, read as data (KDE's
    /// <c>kdeglobals</c> and GTK's <c>settings.ini</c>); null for what the files don't say.
    /// </summary>
    internal static (string? Ui, string? Mono) ReadDesktopFonts(string configHome)
    {
        string? ui = null, mono = null;
        try
        {
            var kde = Path.Combine(configHome, "kdeglobals");
            if (File.Exists(kde))
            {
                string section = string.Empty;
                foreach (var raw in File.ReadLines(kde).Take(2000))
                {
                    var line = raw.Trim();
                    if (line.StartsWith('['))
                    {
                        section = line;
                    }
                    else if (section == "[General]")
                    {
                        if (line.StartsWith("font=", StringComparison.Ordinal))
                        {
                            ui ??= FirstField(line[5..]);
                        }
                        else if (line.StartsWith("fixed=", StringComparison.Ordinal))
                        {
                            mono ??= FirstField(line[6..]);
                        }
                    }
                }
            }

            var gtk = Path.Combine(configHome, "gtk-3.0", "settings.ini");
            if (File.Exists(gtk))
            {
                foreach (var raw in File.ReadLines(gtk).Take(500))
                {
                    var line = raw.Trim();
                    if (ui is null && line.StartsWith("gtk-font-name", StringComparison.Ordinal) && line.IndexOf('=') is > 0 and var eq)
                    {
                        var value = line[(eq + 1)..].Trim();
                        int sp = value.LastIndexOf(' ');
                        ui = sp > 0 && double.TryParse(value[(sp + 1)..], System.Globalization.CultureInfo.InvariantCulture, out _) ? value[..sp] : value;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return (ui, mono);
    }

    private static string? FirstField(string value)
    {
        int comma = value.IndexOf(',');
        var name = (comma < 0 ? value : value[..comma]).Trim();
        return name.Length == 0 ? null : name;
    }
}
