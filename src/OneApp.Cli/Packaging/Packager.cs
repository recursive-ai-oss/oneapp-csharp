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

    internal static readonly string[] MsixProperties = ["OneAppPublisher", "OneAppPublisherName"];

    public static async Task<int> PackageAsync(CliArgs args)
    {
        if (args.Option("format") is "ipa" or "simulator-app")
        {
            return await Ios.IosCommands.PackageAsync(args, args.Option("format")!).ConfigureAwait(false);
        }

        if (args.Option("format") == "msix")
        {
            return await PackageMsixAsync(args).ConfigureAwait(false);
        }

        if (args.Option("format") == "apk")
        {
            return await Android.AndroidCommands.PackageAsync(args).ConfigureAwait(false);
        }

        if (!OperatingSystem.IsLinux())
        {
            throw new CliException("unsupported", "oneapp package builds Linux packages and runs on Linux.", 2);
        }

        var format = args.Option("format") ?? throw new CliException("usage", "Missing --format appimage|deb|msix.", 2);
        if (format is not ("appimage" or "deb"))
        {
            throw new CliException("usage", $"Unknown --format '{format}': use appimage, deb, msix, apk, ipa or simulator-app.", 2);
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

        var output = Path.GetFullPath(args.Option("output") ?? Directory.GetCurrentDirectory());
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

            var code = await Installer.RunAsync("dotnet", publish).ConfigureAwait(false);
            if (code != 0)
            {
                throw new CliException("publish_failed", $"dotnet publish failed with exit code {code}.", 1);
            }

            if (!File.Exists(Path.Combine(stage, name)))
            {
                throw new CliException("publish_failed", $"The publish folder has no '{name}' program.", 1);
            }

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

                tree.Add(PackageEntry.Bytes($"usr/share/doc/{package}/copyright", Utf8(Copyright(p, displayName))));
                var description = p.GetValueOrDefault("OneAppComment") is { Length: > 0 } c ? c : displayName;
                if (p.GetValueOrDefault("OneAppDescription") is { Length: > 0 } longText)
                {
                    description += "\n" + longText;
                }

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
                await using (var fs = new FileStream(file, FileMode.Create, FileAccess.ReadWrite))
                {
                    fs.Write(runtime);
                    SquashfsWriter.Write(fs, tree, (uint)mtime);
                }

                Installer.MakeExecutable(file);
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
            var mode = rel == program || executable
                ? (UnixFileMode)0b111_101_101
                : (UnixFileMode)0b110_100_100;
            list.Add(PackageEntry.FromFile(root + "/" + rel, path, mode));
        }

        return list;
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

        return Resolve(needed, glibc, extra);
    }

    internal static (List<string> Depends, List<string> Recommends) Resolve(IEnumerable<string> needed, (int Major, int Minor)? glibc, string? extra)
    {
        var depends = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var soname in needed.Concat(OpenedAtRunTime).Append("libc.so.6"))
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

    internal static string Copyright(Dictionary<string, string> p, string displayName)
    {
        var sb = new StringBuilder();
        sb.Append(displayName).Append('\n');
        sb.Append("License: ").Append(p.GetValueOrDefault("OneAppLicense") is { Length: > 0 } l ? l : "see the project").Append('\n');
        if (p.GetValueOrDefault("OneAppHomepage") is { Length: > 0 } h)
        {
            sb.Append("Source: ").Append(h).Append('\n');
        }

        return sb.ToString();
    }

    private static byte[] Utf8(string s) => new UTF8Encoding(false).GetBytes(s);

    // An MSIX is a zip of the published folder plus a manifest. The program is published for Windows: with NativeAOT when this runs on
    // Windows (which can link it), and as a self-contained build elsewhere, where the linker for Windows is not available.
    private static async Task<int> PackageMsixAsync(CliArgs args)
    {
        var project = Installer.FindProject(args.Word(1, "project file or folder"));
        var output = Path.GetFullPath(args.Option("output") ?? Directory.GetCurrentDirectory());
        var r = await BuildMsixAsync(args, project, output).ConfigureAwait(false);
        Console.Out.WriteLine(Installer.Json(("format", "msix"), ("file", r.File), ("size", new FileInfo(r.File).Length.ToString(CultureInfo.InvariantCulture)), ("package", r.AppId), ("version", r.Version), ("publisher", r.Publisher), ("signed", r.Signed ? "true" : "false"), ("timestamped", r.Timestamped ? "true" : "false"), ("note", r.Note)));
        if (r.Note is not null)
        {
            Console.Error.WriteLine("oneapp: " + r.Note);
        }

        return 0;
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

            var code = await Installer.RunAsync("dotnet", publish).ConfigureAwait(false);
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
            var manifest = new MsixManifest(appId, publisher, version, arch, displayName, publisherName, p.GetValueOrDefault("OneAppComment") is { Length: > 0 } c ? c : displayName, exe, logoPart);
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
