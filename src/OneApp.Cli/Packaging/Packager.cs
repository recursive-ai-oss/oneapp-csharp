using System.Globalization;
using System.Text;

namespace OneApp.Cli.Packaging;

/// <summary>
/// <c>oneapp package</c>: publishes the app and wraps it in a file a person can download and install on Linux, either a Debian package or an
/// AppImage. Both are written by this tool itself; no packaging program has to be installed (the AppImage runtime is fetched, see
/// <see cref="AppImageRuntime"/>).
/// </summary>
internal static class Packager
{
    internal static readonly string[] ExtraProperties = ["OneAppMaintainer", "OneAppHomepage", "OneAppLicense", "OneAppPackageName", "OneAppDebDepends", "OneAppDescription", "OneAppDebSection"];

    // Libraries the platform layer opens with dlopen at run time, so they never show up as DT_NEEDED. Without them there is no window.
    // Wayland and X11 are both listed because the same binary uses whichever session it finds.
    internal static readonly string[] OpenedAtRunTime = ["libvulkan.so.1", "libwayland-client.so.0", "libX11.so.6", "libxkbcommon.so.0"];

    // Opened only when present, for the X11 session's keyboard handling.
    // Libraries the .NET runtime opens only when they are installed, to feed a tracing tool. A file in a published folder that names one of them
    // (the trace provider is removed before this point, but a runtime release may add another file that asks) must not become a hard Depends, or a
    // failure for want of a package name: the name differs between distributions (liblttng-ust.so.0, .so.1) and the program runs without it.
    internal static bool IsOptionalRuntimeLibrary(string soname) => soname.StartsWith("liblttng-ust.so", StringComparison.Ordinal);

    internal static readonly string[] OpenedWhenPresent = ["libX11-xcb.so.1", "libxkbcommon-x11.so.0"];

    // Debian package names for shared-library sonames (Debian and Ubuntu).
    private static readonly Dictionary<string, string> SonameToPackage = new(StringComparer.Ordinal)
    {
        ["libc.so.6"] = "libc6",
        ["libm.so.6"] = "libc6",
        ["libdl.so.2"] = "libc6",
        ["libpthread.so.0"] = "libc6",
        ["librt.so.1"] = "libc6",
        ["libutil.so.1"] = "libc6",
        ["ld-linux-x86-64.so.2"] = "libc6",
        ["ld-linux-aarch64.so.1"] = "libc6",
        ["libresolv.so.2"] = "libc6",
        ["libgcc_s.so.1"] = "libgcc-s1",
        ["libstdc++.so.6"] = "libstdc++6",
        ["libz.so.1"] = "zlib1g",
        ["libvulkan.so.1"] = "libvulkan1",
        ["libwayland-client.so.0"] = "libwayland-client0",
        ["libX11.so.6"] = "libx11-6",
        ["libX11-xcb.so.1"] = "libx11-xcb1",
        ["libxkbcommon.so.0"] = "libxkbcommon0",
        ["libxkbcommon-x11.so.0"] = "libxkbcommon-x11-0",
    };

    private static readonly System.Buffers.SearchValues<char> DnSpecials = System.Buffers.SearchValues.Create(",+;<>#=");

    internal static readonly string[] MsixProperties = ["OneAppPublisher", "OneAppPublisherName"];

    public static async Task<int> PackageAsync(CliArgs args)
    {
        if (args.Option("format") is "ipa" or "simulator-app")
        {
            return await Ios.IosCommands.PackageAsync(args, args.Option("format")!).ConfigureAwait(false);
        }

        if (args.Positional.Count > 2)
        {
            throw new CliException("stray_arguments", $"'{string.Join(' ', args.Positional.Skip(2))}' is not part of the command. A value with spaces or commas, such as a publisher, was probably split by the shell: quote it, or set it in the project (<OneAppPublisher>CN=Name, LLC</OneAppPublisher>), which does not depend on the shell.", 2);
        }

        if (args.Option("format") == "msix")
        {
            return await PackageMsixAsync(args).ConfigureAwait(false);
        }

        if (args.Option("format") is "apk" or "aab")
        {
            return await Android.AndroidCommands.PackageAsync(args).ConfigureAwait(false);
        }

        if (args.Option("format") == "zip")
        {
            return await UpdatePackaging.ZipAsync(args).ConfigureAwait(false);
        }

        if (args.Option("format") == "web")
        {
            return await PackageWebAsync(args).ConfigureAwait(false);
        }

        if (!OperatingSystem.IsLinux())
        {
            throw new CliException("unsupported", "oneapp package builds Linux packages and runs on Linux.", 2);
        }

        var format = args.Option("format") ?? throw new CliException("usage", "Missing --format appimage|deb|msix|web.", 2);
        if (format is not ("appimage" or "deb"))
        {
            throw new CliException("usage", $"Unknown --format '{format}': use appimage, deb, msix, web, apk, aab, ipa or simulator-app.", 2);
        }

        var project = Installer.FindProject(args.Word(1, "project file or folder"));
        var projectDir = Path.GetDirectoryName(project)!;
        var p = await Installer.ReadProperties(project, ExtraProperties).ConfigureAwait(false);
        var appId = Installer.RequireAppId(p, project);
        var rid = args.Option("rid") ?? "linux-" + (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64");
        if (rid is not ("linux-x64" or "linux-arm64"))
        {
            throw new CliException("usage", $"Unknown --rid '{rid}': use linux-x64 or linux-arm64.", 2);
        }

        var output = OutputFolder(args, project);
        var name = p.GetValueOrDefault("AssemblyName") is { Length: > 0 } an ? an : Path.GetFileNameWithoutExtension(project);
        var version = p.GetValueOrDefault("OneAppVersion") is { Length: > 0 } v ? v : "1.0.0";
        DebPackage.CheckVersion(version);
        var package = DebPackage.PackageName(p.GetValueOrDefault("OneAppPackageName") is { Length: > 0 } pn ? pn : name);
        var displayName = p.GetValueOrDefault("OneAppName") is { Length: > 0 } dn ? dn : appId;

        byte[]? icon = null;
        string? iconExt = null;
        string? iconFolder = null;
        if (p.GetValueOrDefault("OneAppIcon") is { Length: > 0 } iconPath)
        {
            var source = Path.GetFullPath(Path.Combine(projectDir, iconPath));
            if (!File.Exists(source))
            {
                throw new CliException("icon_missing", $"OneAppIcon points at '{source}', which does not exist.", 2);
            }

            icon = await File.ReadAllBytesAsync(source).ConfigureAwait(false);
            if (source.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            {
                iconExt = ".svg";
                iconFolder = "scalable";
            }
            else
            {
                var (w, h) = Installer.PngSize(icon) ?? throw new CliException("icon_invalid", $"'{source}' is not a PNG or SVG image.", 2);
                iconExt = ".png";
                iconFolder = $"{w.ToString(CultureInfo.InvariantCulture)}x{h.ToString(CultureInfo.InvariantCulture)}";
            }
        }
        else if (format == "appimage")
        {
            throw new CliException("no_icon", "An AppImage needs an icon: set <OneAppIcon> (a PNG or SVG path relative to the project).", 2);
        }

        // Fail on a missing maintainer before the long publish.
        var maintainer = p.GetValueOrDefault("OneAppMaintainer");
        if (format == "deb" && string.IsNullOrWhiteSpace(maintainer))
        {
            throw new CliException("no_maintainer", "A Debian package names its maintainer. Add <OneAppMaintainer>Your Name &lt;you@example.org&gt;</OneAppMaintainer> to the project.", 2);
        }

        var stage = Path.Combine(Path.GetTempPath(), "oneapp-package-" + Guid.NewGuid().ToString("N"));
        try
        {
            var publish = new List<string> { "publish", project, "-c", args.Option("configuration") ?? "Release", "-r", rid, "-o", stage, "--nologo", "-v", "quiet", "-clp:NoSummary" };
            if (args.Flag("no-aot"))
            {
                publish.AddRange(["-p:PublishAot=false", "--self-contained"]);
            }

            var code = await Installer.RunAsync(DotnetHost.Path(), publish).ConfigureAwait(false);
            if (code != 0)
            {
                var hostArm = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64;
                var cross = rid == (hostArm ? "linux-x64" : "linux-arm64");
                throw new CliException("publish_failed", $"dotnet publish failed with exit code {code}." + Installer.TempSpaceHint() + (cross && !args.Flag("no-aot")
                    ? $" Building a NativeAOT program for {rid} on this machine needs a cross compiler and that architecture's system libraries (clang, lld and the {(hostArm ? "x86-64" : "aarch64")} cross toolchain, see the .NET NativeAOT cross-compilation documentation); build on a {rid[6..]} machine instead, or pass --no-aot for a self-contained managed build."
                    : string.Empty), 1);
            }

            if (!File.Exists(Path.Combine(stage, name)))
            {
                throw new CliException("publish_failed", $"The publish folder has no '{name}' program.", 1);
            }

            DropRuntimeTracing(stage);
            Directory.CreateDirectory(output);
            var mtime = long.TryParse(Environment.GetEnvironmentVariable("SOURCE_DATE_EPOCH"), out var sde) ? sde : DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string file;
            string[]? depends = null;
            if (format == "deb")
            {
                var arch = rid == "linux-arm64" ? "arm64" : "amd64";
                file = Path.Combine(output, $"{package}_{version}_{arch}.deb");
                var tree = AppFiles(stage, "usr/lib/" + package, name);
                var (needs, recommends) = Dependencies(stage, p.GetValueOrDefault("OneAppDebDepends"));
                depends = [.. needs];
                tree.Add(PackageEntry.Link("usr/bin/" + package, "../lib/" + package + "/" + name));
                tree.Add(PackageEntry.Bytes($"usr/share/applications/{appId}.desktop", Utf8(Installer.DesktopEntry(appId, p, "/usr/bin/" + package, icon is not null))));
                if (icon is not null)
                {
                    tree.Add(PackageEntry.Bytes($"usr/share/icons/hicolor/{iconFolder}/apps/{appId}{iconExt}", icon));
                }

                // Under /usr/share/mime/packages dpkg's triggers rebuild the system database, so the app's own file types are known once the package is installed.
                if (Declarations.SharedMimeInfo(Declarations.DocumentTypes(p)) is { } mimeXml)
                {
                    tree.Add(PackageEntry.Bytes($"usr/share/mime/packages/{appId}.xml", Utf8(mimeXml)));
                }

                tree.Add(PackageEntry.Bytes($"usr/share/doc/{package}/copyright", Utf8(Copyright(p, displayName, package, maintainer!, mtime))));
                // Debian Policy 4.4: a package with no revision in its version (no '-') is native, and names its changelog changelog.gz.
                tree.Add(PackageEntry.Bytes($"usr/share/doc/{package}/{(version.Contains('-', StringComparison.Ordinal) ? "changelog.Debian.gz" : "changelog.gz")}", Gzip(Utf8(Changelog(package, version, maintainer!, mtime)))));
                var description = p.GetValueOrDefault("OneAppComment") is { Length: > 0 } c ? c : displayName;
                // Policy 3.4: the long description follows the synopsis; without one the package would have none, so say what it is.
                description += "\n" + (p.GetValueOrDefault("OneAppDescription") is { Length: > 0 } longText ? longText : $"{displayName} is a desktop application built with OneApp.");

                var control = new DebControl(
                    package, version, arch, maintainer!, description, needs, recommends,
                    p.GetValueOrDefault("OneAppDebSection") is { Length: > 0 } sec ? sec : "utils",
                    p.GetValueOrDefault("OneAppHomepage"));
                DebPackage.Write(file, control, tree, mtime);
            }
            else
            {
                var arch = rid == "linux-arm64" ? "aarch64" : "x86_64";
                var safe = new string(displayName.Select(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '.' ? ch : '_').ToArray());
                file = Path.Combine(output, $"{safe}-{version}-{arch}.AppImage");
                var runtime = await AppImageRuntime.GetAsync(arch).ConfigureAwait(false);
                var tree = AppFiles(stage, "usr/bin", name);
                tree.Add(PackageEntry.Bytes("AppRun", Utf8(AppRun(name)), (UnixFileMode)0b111_101_101));
                tree.Add(PackageEntry.Bytes($"{appId}.desktop", Utf8(AppImageDesktop(appId, p, name, version, icon is not null))));
                tree.Add(PackageEntry.Bytes(appId + iconExt, icon!));
                tree.Add(PackageEntry.Bytes(".DirIcon", icon!));
                if (Declarations.SharedMimeInfo(Declarations.DocumentTypes(p)) is { } mimeXml)
                {
                    // Next to the desktop entry, where `oneapp install` finds it and installs it for the user.
                    tree.Add(PackageEntry.Bytes(AppImageInstaller.MimePackageName(appId), Utf8(mimeXml)));
                }
                await using (var fs = new FileStream(file, FileMode.Create, FileAccess.ReadWrite))
                {
                    fs.Write(runtime);
                    SquashfsWriter.Write(fs, tree, (uint)mtime);
                }

                Installer.MakeExecutable(file);
            }

            if (args.Flag("update-manifest") && format == "appimage")
            {
                await UpdatePackaging.AddAsync(args, project, "appimage", UpdatePackaging.ArchOf(rid), file, appId, version).ConfigureAwait(false);
            }

            Console.Out.WriteLine(Installer.Json(("format", format), ("file", file), ("size", new FileInfo(file).Length.ToString(CultureInfo.InvariantCulture)), ("package", package), ("version", version), ("depends", depends is null ? null : string.Join(", ", depends))));
            return 0;
        }
        finally
        {
            if (Directory.Exists(stage))
            {
                Directory.Delete(stage, recursive: true);
            }
        }
    }

    /// <summary>The published folder's files under <paramref name="root"/>, with the permissions they have on disk and the program executable.</summary>
    internal static List<PackageEntry> AppFiles(string stage, string root, string program)
    {
        var list = new List<PackageEntry>();
        foreach (var path in Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(stage, path).Replace('\\', '/');
            if (IsDevelopmentOnly(path))
            {
                continue;
            }

            var executable = !OperatingSystem.IsWindows() && (File.GetUnixFileMode(path) & UnixFileMode.UserExecute) != 0;
            // A shared library is mapped, not run, so it is not executable (Debian Policy 10.2); only the program and other tools are.
            var library = Path.GetFileName(rel).Contains(".so", StringComparison.Ordinal);
            var mode = rel == program || (executable && !library && IsProgramFile(path))
                ? (UnixFileMode)0b111_101_101
                : (UnixFileMode)0b110_100_100;
            list.Add(PackageEntry.FromFile(root + "/" + rel, path, mode));
        }

        return list;
    }

    // Only a native program or a script is executable; the managed assemblies of a self-contained publish carry the execute bit from the build
    // but are data to the loader (Debian Policy 10.9).
    private static bool IsProgramFile(string path)
    {
        if (ElfInfo.Read(path) is not null)
        {
            return true;
        }

        using var f = File.OpenRead(path);
        var head = new byte[2];
        return f.Read(head) == 2 && head[0] == '#' && head[1] == '!';
    }

    // Symbol and API-documentation files a publish leaves next to the program; a person installing the app has no use for them, and the
    // symbol file of a native program is bigger than the program.
    private static bool IsDevelopmentOnly(string path)
    {
        if (path.EndsWith(".dbg", StringComparison.Ordinal) || path.EndsWith(".pdb", StringComparison.Ordinal))
        {
            return true;
        }

        if (!path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        using var f = File.OpenRead(path);
        var head = new byte[256];
        var n = f.Read(head);
        return Encoding.UTF8.GetString(head, 0, n).Contains("<doc>", StringComparison.Ordinal);
    }

    /// <summary>
    /// Debian dependencies for the published files: every <c>DT_NEEDED</c> library the files themselves don't carry, mapped to its package, with
    /// glibc's minimum version taken from the symbol versions used, plus the libraries opened at run time.
    /// </summary>
    internal static (List<string> Depends, List<string> Recommends) Dependencies(string stage, string? extra)
    {
        var carried = Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories).Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal);
        var needed = new SortedSet<string>(StringComparer.Ordinal);
        (int Major, int Minor)? glibc = null;
        foreach (var f in Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories))
        {
            if (ElfInfo.Read(f) is not { } info)
            {
                continue;
            }

            foreach (var n in info.Needed.Where(n => !carried.Contains(n)))
            {
                needed.Add(n);
            }

            if (info.GlibcVersion is { } g && (glibc is null || g.CompareTo(glibc.Value) > 0))
            {
                glibc = g;
            }
        }

        if (FloorWarning(glibc) is { } warning)
        {
            Console.Error.WriteLine("oneapp: warning: " + warning);
        }

        return Resolve(needed, glibc, extra);
    }

    /// <summary>
    /// The glibc a NativeAOT program needs on any machine built on glibc 2.34 or newer: the C library took over the thread and dynamic-loading
    /// functions in 2.34, and a program linked after that binds to them there. A program needing more than this imports something a newer
    /// glibc changed on purpose, so it will not start on the distributions in between.
    /// </summary>
    internal static readonly (int Major, int Minor) GlibcBaseline = (2, 34);

    /// <summary>The message for a program whose glibc requirement is above <see cref="GlibcBaseline"/>, or null when it is not.</summary>
    internal static string? FloorWarning((int Major, int Minor)? glibc) =>
        glibc is { } g && g.CompareTo(GlibcBaseline) > 0
            ? $"the program needs glibc {g.Major}.{g.Minor}, newer than the {GlibcBaseline.Major}.{GlibcBaseline.Minor} that current distributions share, so it will not start on older ones. " +
              "Something it calls binds to a symbol version added after that. RecursiveAI.OneApp binds the math functions to older versions at link time " +
              "(OneAppGlibcCompat, on by default); if that property is false, or the symbol is another one (find it with objdump -T program | grep GLIBC_" + $"{g.Major}.{g.Minor}" + "), build on the oldest distribution you want to support."
            : null;

    internal static (List<string> Depends, List<string> Recommends) Resolve(IEnumerable<string> needed, (int Major, int Minor)? glibc, string? extra)
    {
        var depends = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var soname in needed.Where(n => !IsOptionalRuntimeLibrary(n)).Concat(OpenedAtRunTime).Append("libc.so.6"))
        {
            var pkg = SonameToPackage.GetValueOrDefault(soname)
                ?? throw new CliException("unknown_library", $"The program needs {soname}, and oneapp does not know which Debian package provides it. Name the package that provides it in <OneAppDebDepends>.", 2);
            if (pkg != "libc6")
            {
                depends.Add(pkg);
            }
        }

        var list = new List<string> { glibc is { } g ? $"libc6 (>= {g.Major}.{g.Minor})" : "libc6" };
        list.AddRange(depends);
        if (!string.IsNullOrWhiteSpace(extra))
        {
            list.AddRange(extra.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        }

        var recommends = new List<string> { "mesa-vulkan-drivers | libvulkan-driver" };
        recommends.AddRange(OpenedWhenPresent.Select(s => SonameToPackage[s]));
        recommends.Add("xdg-desktop-portal");
        return (list, recommends);
    }

    internal static string AppRun(string program) =>
        "#!/bin/sh\n" +
        "# Starts the program inside the mounted image.\n" +
        "HERE=\"$(dirname \"$(readlink -f \"$0\")\")\"\n" +
        $"exec \"$HERE/usr/bin/{program}\" \"$@\"\n";

    internal static string AppImageDesktop(string appId, Dictionary<string, string> p, string program, string version, bool hasIcon)
    {
        // The AppImage specification wants Exec to name the program inside the image; a desktop integration rewrites it to the .AppImage file.
        // The version key is how AppImage tools tell releases apart.
        var text = Installer.DesktopEntry(appId, p, program, hasIcon);
        return text + "X-AppImage-Version=" + version + "\n";
    }

    /// <summary>
    /// The machine-readable copyright file (Debian Policy 12.5, copyright-format 1.0). The license line is the project's
    /// <c>OneAppLicense</c>; the text itself is the app author's to supply, so the paragraph points at the source.
    /// </summary>
    internal static string Copyright(Dictionary<string, string> p, string displayName, string package, string maintainer, long mtime)
    {
        var license = p.GetValueOrDefault("OneAppLicense") is { Length: > 0 } l ? l : "custom";
        var year = DateTimeOffset.FromUnixTimeSeconds(mtime).UtcDateTime.Year.ToString(CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        sb.Append("Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/\n");
        sb.Append("Upstream-Name: ").Append(displayName).Append('\n');
        if (p.GetValueOrDefault("OneAppHomepage") is { Length: > 0 } h)
        {
            sb.Append("Source: ").Append(h).Append('\n');
        }

        sb.Append("\nFiles: *\n");
        sb.Append("Copyright: ").Append(year).Append(' ').Append(maintainer.Replace('\n', ' ')).Append('\n');
        sb.Append("License: ").Append(license).Append('\n');
        sb.Append("\nLicense: ").Append(license).Append('\n');
        sb.Append(" The license text is distributed with the application's source.\n");
        return sb.ToString();
    }

    /// <summary>
    /// The package's changelog in the format Debian Policy 4.4 describes, with one entry for this version, so <c>dpkg</c> tools and lintian find the
    /// file every package carries. The date is the build time (or <c>SOURCE_DATE_EPOCH</c>).
    /// </summary>
    internal static string Changelog(string package, string version, string maintainer, long mtime)
    {
        var date = DateTimeOffset.FromUnixTimeSeconds(mtime).UtcDateTime.ToString("ddd, dd MMM yyyy HH:mm:ss +0000", CultureInfo.InvariantCulture);
        return $"{package} ({version}) unstable; urgency=medium\n\n  * Release {version}.\n\n -- {DebPackage.QuoteContact(maintainer.Replace('\n', ' ').Trim())}  {date}\n";
    }

    // gzip -n -9: no name or time in the header, so the same input gives the same bytes.
    internal static byte[] Gzip(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true))
        {
            gz.Write(data);
        }

        return ms.ToArray();
    }

    // The runtime's LTTng trace provider is loaded only when the tracing library is present, and nothing a desktop app does needs it. Leaving it in a
    // package makes the package depend on a library whose name changes between distributions (liblttng-ust.so.0 on older ones, .so.1 on newer).
    internal static void DropRuntimeTracing(string stage)
    {
        foreach (var f in Directory.EnumerateFiles(stage, "libcoreclrtraceptprovider.so", SearchOption.AllDirectories))
        {
            File.Delete(f);
        }
    }

    private static byte[] Utf8(string s) => new UTF8Encoding(false).GetBytes(s);

    /// <summary>
    /// <c>--format web</c>: publishes a <c>browser-wasm</c> project and copies its static site to <c>&lt;output&gt;/&lt;name&gt;-&lt;version&gt;-web</c>, a folder any
    /// static file server can host. Runs on every OS: nothing in a browser build is native.
    /// </summary>
    /// <summary>
    /// Where a package is written: <c>--output</c>, else the <c>dist</c> folder beside the project file, the same for every format, so the files
    /// to hand out are in one place and one ignore line covers them.
    /// </summary>
    internal static string OutputFolder(CliArgs args, string project) =>
        Path.GetFullPath(args.Option("output") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(project))!, "dist"));

    private static async Task<int> PackageWebAsync(CliArgs args)
    {
        var project = Installer.FindProject(args.Word(1, "project file or folder"));
        var p = await Installer.ReadProperties(project).ConfigureAwait(false);
        var name = p.GetValueOrDefault("AssemblyName") is { Length: > 0 } an ? an : Path.GetFileNameWithoutExtension(project);
        var version = p.GetValueOrDefault("OneAppVersion") is { Length: > 0 } v ? v : "1.0.0";
        var output = OutputFolder(args, project);
        var safe = new string(name.Select(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '.' or '_' ? ch : '_').ToArray());
        var folder = Path.Combine(output, $"{safe}-{version}-web");
        var stage = Path.Combine(Path.GetTempPath(), "oneapp-package-" + Guid.NewGuid().ToString("N"));
        try
        {
            var publish = new List<string> { "publish", project, "-c", args.Option("configuration") ?? "Release", "-o", stage, "--nologo", "-v", "quiet", "-clp:NoSummary" };
            var code = await Installer.RunAsync(DotnetHost.Path(), publish).ConfigureAwait(false);
            if (code != 0)
            {
                throw new CliException("publish_failed", $"dotnet publish failed with exit code {code}. A web package needs a Microsoft.NET.Sdk.WebAssembly project and the wasm-tools workload (dotnet workload install wasm-tools).", 1);
            }

            var site = Path.Combine(stage, "wwwroot");
            if (!File.Exists(Path.Combine(site, "index.html")))
            {
                throw new CliException("publish_failed", "The publish folder has no wwwroot/index.html: a web package needs a Microsoft.NET.Sdk.WebAssembly project with an index.html in its wwwroot.", 2);
            }

            Directory.CreateDirectory(output);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }

            long bytes = 0;
            var count = 0;
            foreach (var file in Directory.EnumerateFiles(site, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(folder, Path.GetRelativePath(site, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
                bytes += new FileInfo(target).Length;
                count++;
            }

            Console.Out.WriteLine(Installer.Json(("format", "web"), ("folder", folder), ("files", count.ToString(CultureInfo.InvariantCulture)), ("size", bytes.ToString(CultureInfo.InvariantCulture)), ("package", safe), ("version", version), ("entry", "index.html")));
            return 0;
        }
        finally
        {
            if (Directory.Exists(stage))
            {
                Directory.Delete(stage, recursive: true);
            }
        }
    }

    // An MSIX is a zip of the published folder plus a manifest. The program is published for Windows: with NativeAOT when this runs on
    // Windows (which can link it), and as a self-contained build elsewhere, where the linker for Windows is not available.
    private static async Task<int> PackageMsixAsync(CliArgs args)
    {
        var project = Installer.FindProject(args.Word(1, "project file or folder"));
        var output = OutputFolder(args, project);
        var r = await BuildMsixAsync(args, project, output).ConfigureAwait(false);
        if (args.Flag("update-manifest"))
        {
            await UpdatePackaging.AddAsync(args, project, "msix", UpdatePackaging.ArchOf(args.Option("rid") ?? "win-" + (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64")), r.File, r.AppId, r.Version).ConfigureAwait(false);
        }

        Console.Out.WriteLine(Installer.Json(("format", "msix"), ("file", r.File), ("size", new FileInfo(r.File).Length.ToString(CultureInfo.InvariantCulture)), ("package", r.AppId), ("version", r.Version), ("publisher", r.Publisher), ("signed", r.Signed ? "true" : "false"), ("timestamped", r.Timestamped ? "true" : "false"), ("note", r.Note)));
        if (r.Note is not null)
        {
            Console.Error.WriteLine("oneapp: " + r.Note);
        }

        return 0;
    }

    /// <summary>
    /// Puts back the quotes a shell took out of a publisher name. Windows PowerShell 5 passes <c>CN="Name, LLC"</c> to a program as
    /// <c>CN=Name, LLC</c>, which reads as two parts; a part that is not <c>key=value</c> belongs to the value before it, so it is joined back
    /// and the value is quoted (RFC 4514 allows a quoted comma). A name that still carries its quotes is left alone.
    /// </summary>
    internal static string RepairPublisher(string publisher)
    {
        if (publisher.Contains('"', StringComparison.Ordinal))
        {
            return publisher;
        }

        var parts = new List<(string Key, string Value)>();
        foreach (var piece in publisher.Split(','))
        {
            var eq = piece.IndexOf('=', StringComparison.Ordinal);
            var isPair = eq > 0 && piece[..eq].Trim() is { Length: > 0 } key && key.All(c => char.IsAsciiLetterOrDigit(c) || c == '.');
            if (isPair)
            {
                parts.Add((piece[..eq].Trim(), piece[(eq + 1)..].Trim()));
            }
            else if (parts.Count > 0)
            {
                parts[^1] = (parts[^1].Key, parts[^1].Value + ", " + piece.Trim());
            }
            else
            {
                return publisher;
            }
        }

        return string.Join(", ", parts.Select(x => x.Key + "=" + (x.Value.AsSpan().IndexOfAny(DnSpecials) >= 0 ? "\"" + x.Value + "\"" : x.Value)));
    }

    /// <summary>
    /// True when <paramref name="given"/> is the start of <paramref name="subject"/> once quotes and spaces are ignored: what a shell leaves of a
    /// subject such as <c>CN="Name, LLC", O="Name, LLC"</c> when it splits the argument at a space. The package then takes the certificate's own subject,
    /// the only publisher Windows accepts for it.
    /// </summary>
    internal static bool IsCutShort(string given, string subject)
    {
        static string Flat(string s) => new(s.Where(c => c is not ('"' or ' ')).ToArray());
        var g = Flat(given);
        return g.Length > 0 && !string.Equals(g, Flat(subject), StringComparison.OrdinalIgnoreCase) && Flat(subject).StartsWith(g, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The package <see cref="BuildMsixAsync"/> wrote.</summary>
    internal sealed record MsixResult(string File, string AppId, string Version, string Publisher, bool Signed, bool Timestamped, string? Note);

    /// <summary>
    /// Publishes the app for Windows and writes its .msix into <paramref name="output"/>, signed when a certificate is configured
    /// (<see cref="SigningConfig"/>). The publisher defaults to the certificate's subject and must equal it.
    /// </summary>
    internal static async Task<MsixResult> BuildMsixAsync(CliArgs args, string project, string output)
    {
        var projectDir = Path.GetDirectoryName(project)!;
        var p = await Installer.ReadProperties(project, [.. ExtraProperties, .. MsixProperties, .. SigningConfig.ProjectProperties]).ConfigureAwait(false);
        var signing = SigningConfig.ForCommand(args, p, projectDir).Windows();
        using var cert = signing is null || signing.Cloud is not null ? null : MsixSigner.LoadCertificate(signing);
        var cloud = signing?.Cloud;
        var appId = Installer.RequireAppId(p, project);
        MsixPackage.CheckIdentityName(appId);
        var rid = args.Option("rid") ?? "win-" + (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64");
        if (rid is not ("win-x64" or "win-arm64"))
        {
            throw new CliException("usage", $"Unknown --rid '{rid}': use win-x64 or win-arm64.", 2);
        }

        var publisher = args.Option("publisher") ?? (p.GetValueOrDefault("OneAppPublisher") is { Length: > 0 } pp ? pp : cert?.SubjectName.Name);
        if (publisher is not null)
        {
            publisher = RepairPublisher(publisher);
            if (cert is not null && IsCutShort(publisher, cert.SubjectName.Name))
            {
                publisher = cert.SubjectName.Name;
            }
        }

        if (cloud is not null && string.IsNullOrWhiteSpace(publisher))
        {
            throw new CliException("no_publisher", "Cloud signing keeps the certificate in the service, so its subject is not known here. Pass --publisher with the certificate profile's subject, or set <OneAppPublisher> in the project.", 2);
        }

        if (string.IsNullOrWhiteSpace(publisher) || !publisher.Contains('=', StringComparison.Ordinal))
        {
            throw new CliException("no_publisher", "An MSIX names its publisher, which must equal the subject of the certificate that signs it. Pass --publisher \"CN=Your Name\" or set <OneAppPublisher> in the project (or configure a certificate, whose subject is then used).", 2);
        }

        if (cert is not null)
        {
            MsixSigner.CheckPublisher(cert, publisher);
        }

        var name = p.GetValueOrDefault("AssemblyName") is { Length: > 0 } an ? an : Path.GetFileNameWithoutExtension(project);
        var version = MsixPackage.FourPartVersion(p.GetValueOrDefault("OneAppVersion") is { Length: > 0 } v ? v : "1.0.0");
        var displayName = p.GetValueOrDefault("OneAppName") is { Length: > 0 } dn ? dn : appId;
        var publisherName = p.GetValueOrDefault("OneAppPublisherName") is { Length: > 0 } pn ? pn : publisher[(publisher.IndexOf('=', StringComparison.Ordinal) + 1)..].Split(',')[0].Trim();
        var iconPath = p.GetValueOrDefault("OneAppIcon") is { Length: > 0 } ip ? Path.GetFullPath(Path.Combine(projectDir, ip)) : null;
        if (iconPath is null || !File.Exists(iconPath))
        {
            throw new CliException("no_icon", "An MSIX needs a logo: set <OneAppIcon> to a PNG path relative to the project.", 2);
        }

        var logo = await File.ReadAllBytesAsync(iconPath).ConfigureAwait(false);
        if (Installer.PngSize(logo) is null)
        {
            throw new CliException("icon_invalid", $"'{iconPath}' is not a PNG image.", 2);
        }

        var stage = Path.Combine(Path.GetTempPath(), "oneapp-package-" + Guid.NewGuid().ToString("N"));
        try
        {
            var publish = new List<string> { "publish", project, "-c", args.Option("configuration") ?? "Release", "-r", rid, "-o", stage, "--nologo", "-v", "quiet", "-clp:NoSummary" };
            if (args.Flag("no-aot") || !OperatingSystem.IsWindows())
            {
                publish.AddRange(["-p:PublishAot=false", "--self-contained"]);
            }

            var code = await Installer.RunAsync(DotnetHost.Path(), publish).ConfigureAwait(false);
            if (code != 0)
            {
                throw new CliException("publish_failed", $"dotnet publish failed with exit code {code}.", 1);
            }

            var exe = name + ".exe";
            if (!File.Exists(Path.Combine(stage, exe)))
            {
                throw new CliException("publish_failed", $"The publish folder has no '{exe}' program.", 1);
            }

            Directory.CreateDirectory(output);
            var files = Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
                .Select(f => (Path.GetRelativePath(stage, f).Replace('\\', '/'), f))
                .ToList();
            var arch = rid == "win-arm64" ? "arm64" : "x64";
            var logoPart = "Assets/Logo.png";
            var manifest = new MsixManifest(appId, publisher, version, arch, displayName, publisherName, p.GetValueOrDefault("OneAppComment") is { Length: > 0 } c ? c : displayName, exe, logoPart, Declarations.Schemes(p), Declarations.DocumentTypes(p));
            var file = Path.Combine(output, $"{appId}_{version}_{arch}.msix");
            var time = long.TryParse(Environment.GetEnvironmentVariable("SOURCE_DATE_EPOCH"), out var sde) ? DateTimeOffset.FromUnixTimeSeconds(sde).UtcDateTime : DateTime.UtcNow;
            MsixPackage.Write(file, manifest, files, logo, time, reserveSignature: cert is not null);
            string? note = null;
            if (cloud is not null)
            {
                await CloudSigner.SignAsync(file, signing!).ConfigureAwait(false);
            }
            else if (cert is not null)
            {
                await MsixSigner.SignAsync(file, cert, signing!.TimestampUrl).ConfigureAwait(false);
                if (signing.TimestampUrl is null)
                {
                    note = "signed without a timestamp: the signature stops being valid when the certificate expires. Set ONEAPP_TIMESTAMP_URL (for example http://timestamp.digicert.com).";
                }
            }
            else
            {
                note = "not signed: Windows installs only signed packages. Configure a certificate once (ONEAPP_WINDOWS_CERT and ONEAPP_WINDOWS_CERT_PASSWORD, or the signing file; see docs/packaging.md).";
            }

            return new MsixResult(file, appId, version, publisher, cert is not null || cloud is not null, cloud is not null || (cert is not null && signing!.TimestampUrl is not null), note);
        }
        finally
        {
            if (Directory.Exists(stage))
            {
                Directory.Delete(stage, recursive: true);
            }
        }
    }
}
