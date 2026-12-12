using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OneApp.Cli;

/// <summary>
/// Installs an app for the current user the way the freedesktop specs describe: the published app under the user's data folder, a desktop entry
/// in <c>applications</c> and the icon in the <c>hicolor</c> icon theme, so the desktop's launcher finds it like any installed program.
/// </summary>
/// <remarks>
/// Layout, with D the data folder (<c>XDG_DATA_HOME</c>, else <c>~/.local/share</c>) and ID the app id:
/// <c>D/oneapp/apps/ID/</c> holds the published files, <c>D/applications/ID.desktop</c> the entry, <c>D/icons/hicolor/WxH/apps/ID.png</c> (or
/// <c>scalable/apps/ID.svg</c>) the icon. The app says what to write through MSBuild properties in its project: <c>OneAppId</c> (required),
/// <c>OneAppName</c>, <c>OneAppComment</c>, <c>OneAppCategories</c>, <c>OneAppIcon</c> (a path relative to the project).
/// </remarks>
internal static class Installer
{
    private static readonly System.Buffers.SearchValues<char> Reserved = System.Buffers.SearchValues.Create(" \t\n\"'\\><~|&;$*?#()`");

    private static readonly string[] Properties = ["OneAppId", "OneAppName", "OneAppComment", "OneAppCategories", "OneAppIcon", "OneAppVersion", "OneAppPublisherName", "AssemblyName", "PublishAot", "OneAppUpdateMinVersion", Declarations.SchemesProperty];

    public static async Task<int> InstallAsync(CliArgs args)
    {
        if (args.Flag("android"))
        {
            return await Android.AndroidCommands.InstallAsync(args).ConfigureAwait(false);
        }

        if (OperatingSystem.IsMacOS())
        {
            return await MacInstaller.InstallAsync(args).ConfigureAwait(false);
        }

        if (OperatingSystem.IsWindows())
        {
            return await WindowsInstaller.InstallAsync(args).ConfigureAwait(false);
        }

        EnsureLinux();
        var first = args.Word(1, "project file or folder, or an .AppImage");
        if (first.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase) && File.Exists(first))
        {
            return await AppImageInstaller.InstallAsync(args, Path.GetFullPath(first)).ConfigureAwait(false);
        }

        if (first.EndsWith(".deb", StringComparison.OrdinalIgnoreCase))
        {
            throw new CliException("usage", "A .deb is installed by the system's package manager: sudo apt install ./file.deb (or dpkg -i). It upgrades an older version in place and apt remove removes it.", 2);
        }

        var project = FindProject(first);
        var projectDir = Path.GetDirectoryName(project)!;
        var p = await ReadProperties(project).ConfigureAwait(false);
        var appId = RequireAppId(p, project);
        var configuration = args.Option("configuration") ?? "Release";
        var rid = args.Option("rid") ?? "linux-" + (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64");
        var data = DataHome();
        var appDir = Path.Combine(data, "oneapp", "apps", appId);
        var stage = Path.Combine(data, "oneapp", "staging-" + Guid.NewGuid().ToString("N"));

        try
        {
            // NativeAOT when the project asks for it, which the app's own project file decides; --no-aot publishes the same app as a
            // self-contained managed build instead, for machines without the native toolchain.
            var publish = new List<string> { "publish", project, "-c", configuration, "-r", rid, "-o", stage, "--nologo", "-v", "quiet", "-clp:NoSummary" };
            if (args.Flag("no-aot"))
            {
                publish.AddRange(["-p:PublishAot=false", "--self-contained"]);
            }

            var code = await RunAsync(DotnetHost.Path(), publish).ConfigureAwait(false);
            if (code != 0)
            {
                throw new CliException("publish_failed", $"dotnet publish failed with exit code {code}.", 1);
            }

            var name = p.GetValueOrDefault("AssemblyName") is { Length: > 0 } an ? an : Path.GetFileNameWithoutExtension(project);
            if (!File.Exists(Path.Combine(stage, name)))
            {
                throw new CliException("publish_failed", $"The publish folder has no '{name}' program.", 1);
            }

            if (Directory.Exists(appDir))
            {
                Directory.Delete(appDir, recursive: true);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(appDir)!);
            Directory.Move(stage, appDir);
        }
        finally
        {
            if (Directory.Exists(stage))
            {
                Directory.Delete(stage, recursive: true);
            }
        }

        var exe = Path.Combine(appDir, p.GetValueOrDefault("AssemblyName") is { Length: > 0 } n2 ? n2 : Path.GetFileNameWithoutExtension(project));
        MakeExecutable(exe);

        string? iconFile = null;
        if (p.GetValueOrDefault("OneAppIcon") is { Length: > 0 } icon)
        {
            var source = Path.GetFullPath(Path.Combine(projectDir, icon));
            iconFile = InstallIcon(data, appId, source);
        }

        var desktop = Path.Combine(data, "applications", appId + ".desktop");
        Directory.CreateDirectory(Path.GetDirectoryName(desktop)!);
        File.WriteAllText(desktop, DesktopEntry(appId, p, exe, iconFile is not null), new UTF8Encoding(false));
        // The desktop entry declares the schemes; the user's defaults are what xdg-open consults, so this app becomes the handler for its own.
        var documents = Declarations.DocumentTypes(p);
        if (Declarations.SharedMimeInfo(documents) is { } mimeXml)
        {
            // Types the app defines are written as a shared-mime-info package, which the file manager and `gio` read once the database is rebuilt.
            var mimePackage = MimePackagePath(data, appId);
            Directory.CreateDirectory(Path.GetDirectoryName(mimePackage)!);
            File.WriteAllText(mimePackage, mimeXml, new UTF8Encoding(false));
            await RefreshDesktopDatabasesAsync(data).ConfigureAwait(false);
        }

        Declarations.SetLinuxDefaults(Declarations.MimeAppsPath(), appId + ".desktop", Declarations.LinuxDefaultMimes(Declarations.Schemes(p), documents));

        Console.Out.WriteLine(Json(("appId", appId), ("version", p.GetValueOrDefault("OneAppVersion") is { Length: > 0 } ver ? ver : "1.0.0"), ("dir", appDir), ("exec", exe), ("desktopFile", desktop), ("icon", iconFile)));
        return 0;
    }

    public static async Task<int> UninstallAsync(CliArgs args)
    {
        if (args.Flag("android"))
        {
            return await Android.AndroidCommands.UninstallAsync(args).ConfigureAwait(false);
        }

        if (OperatingSystem.IsMacOS())
        {
            return await MacInstaller.UninstallAsync(args).ConfigureAwait(false);
        }

        if (OperatingSystem.IsWindows())
        {
            return await WindowsInstaller.UninstallAsync(args).ConfigureAwait(false);
        }

        EnsureLinux();
        var target = args.Word(1, "app id, project file or folder");
        var appId = target;
        if (File.Exists(target) || Directory.Exists(target))
        {
            var project = FindProject(target);
            appId = RequireAppId(await ReadProperties(project).ConfigureAwait(false), project);
        }

        CheckAppId(appId);
        var data = DataHome();
        var removed = new List<string>();
        var appDir = Path.Combine(data, "oneapp", "apps", appId);
        if (Directory.Exists(appDir))
        {
            Directory.Delete(appDir, recursive: true);
            removed.Add(appDir);
        }

        var desktop = Path.Combine(data, "applications", appId + ".desktop");
        if (AppImageInstaller.RecordedImage(desktop) is { Length: > 0 } image && File.Exists(image))
        {
            File.Delete(image);
            removed.Add(image);
        }

        if (File.Exists(desktop))
        {
            File.Delete(desktop);
            removed.Add(desktop);
        }

        if (Declarations.RemoveLinuxDefaults(Declarations.MimeAppsPath(), appId + ".desktop"))
        {
            removed.Add(Declarations.MimeAppsPath());
        }

        var mimePackage = MimePackagePath(data, appId);
        if (File.Exists(mimePackage))
        {
            File.Delete(mimePackage);
            removed.Add(mimePackage);
            await RefreshDesktopDatabasesAsync(data).ConfigureAwait(false);
        }

        var themes = Path.Combine(data, "icons", "hicolor");
        if (Directory.Exists(themes))
        {
            foreach (var size in Directory.GetDirectories(themes))
            {
                foreach (var ext in new[] { ".png", ".svg" })
                {
                    var f = Path.Combine(size, "apps", appId + ext);
                    if (File.Exists(f))
                    {
                        File.Delete(f);
                        removed.Add(f);
                    }
                }
            }
        }

        Console.Out.WriteLine(Json(("appId", appId), ("removed", string.Join('\n', removed))));
        return removed.Count > 0 ? 0 : 1;
    }

    internal static string MimePackagePath(string data, string appId) => Path.Combine(data, "mime", "packages", appId + ".xml");

    /// <summary>
    /// Rebuilds the user's shared-mime-info cache and the desktop-entry cache, so a new or removed type is known at once. The tools ship with the
    /// desktop (shared-mime-info, desktop-file-utils); when they are missing the caches catch up the next time the session refreshes them.
    /// </summary>
    internal static async Task RefreshDesktopDatabasesAsync(string data)
    {
        foreach (var (tool, folder) in new[] { ("update-mime-database", "mime"), ("update-desktop-database", "applications") })
        {
            try
            {
                await RunAsync(tool, [Path.Combine(data, folder)]).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is CliException or System.ComponentModel.Win32Exception)
            {
            }
        }
    }

    internal static string DesktopEntry(string appId, Dictionary<string, string> p, string exe, bool hasIcon)
    {
        var name = p.GetValueOrDefault("OneAppName") is { Length: > 0 } n ? n : appId;
        var sb = new StringBuilder();
        sb.Append("[Desktop Entry]\n")
          .Append("Type=Application\n")
          .Append("Version=1.5\n")
          .Append("Name=").Append(Escape(name)).Append('\n');
        if (p.GetValueOrDefault("OneAppComment") is { Length: > 0 } comment)
        {
            sb.Append("Comment=").Append(Escape(comment)).Append('\n');
        }

        // %U lets a launcher pass files or URLs when the app asks to handle some; an app that ignores them is not bothered.
        sb.Append("Exec=").Append(ExecQuote(exe)).Append(" %U\n");
        if (hasIcon)
        {
            sb.Append("Icon=").Append(appId).Append('\n');
        }

        sb.Append("Terminal=false\n");
        // Desktop Entry Specification, "StartupNotify": without it a launcher gives the program no activation token, so a second launch of a
        // running single-instance app cannot be allowed to raise the first window; the window system treats that as focus stealing.
        sb.Append("StartupNotify=true\n");
        sb.Append(Declarations.DesktopMimeType(Declarations.Schemes(p), Declarations.DocumentTypes(p)));
        // The window's app id is the desktop file's name, which is how the window system ties a window to its entry.
        sb.Append("StartupWMClass=").Append(appId).Append('\n');
        if (p.GetValueOrDefault("OneAppCategories") is { Length: > 0 } categories)
        {
            sb.Append("Categories=").Append(categories.EndsWith(';') ? categories : categories + ";").Append('\n');
        }

        return sb.ToString();
    }

    // Desktop Entry Specification, "The Exec key": a program path with reserved characters is double-quoted, with " ` $ and \ escaped by a
    // backslash; the value-string rules then double every backslash. A literal % is written %%.
    internal static string ExecQuote(string path)
    {
        var s = path.Replace("%", "%%", StringComparison.Ordinal);
        if (s.AsSpan().IndexOfAny(Reserved) < 0)
        {
            return s;
        }

        var sb = new StringBuilder("\"");
        foreach (var c in s)
        {
            if (c is '"' or '`' or '$' or '\\')
            {
                sb.Append('\\');
            }

            sb.Append(c);
        }

        sb.Append('"');
        return sb.ToString().Replace("\\", "\\\\", StringComparison.Ordinal);
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

    // Icon Theme Specification: sizes live in <W>x<H> folders under hicolor, scalable images in "scalable".
    private static string InstallIcon(string data, string appId, string source)
    {
        if (!File.Exists(source))
        {
            throw new CliException("icon_missing", $"OneAppIcon points at '{source}', which does not exist.", 2);
        }

        var bytes = File.ReadAllBytes(source);
        string folder;
        string ext;
        if (source.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        {
            folder = "scalable";
            ext = ".svg";
        }
        else
        {
            var (w, h) = PngSize(bytes) ?? throw new CliException("icon_invalid", $"'{source}' is not a PNG or SVG image.", 2);
            folder = $"{w.ToString(CultureInfo.InvariantCulture)}x{h.ToString(CultureInfo.InvariantCulture)}";
            ext = ".png";
        }

        var dir = Path.Combine(data, "icons", "hicolor", folder, "apps");
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, appId + ext);
        File.WriteAllBytes(target, bytes);
        return target;
    }

    // The width and height in a PNG's IHDR chunk, which follows the 8-byte signature; null when this is not a PNG.
    internal static (int Width, int Height)? PngSize(ReadOnlySpan<byte> png)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (png.Length < 24 || !png[..8].SequenceEqual(signature) || !png.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return null;
        }

        var w = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.Slice(16, 4));
        var h = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.Slice(20, 4));
        return w is > 0 and < 8192 && h is > 0 and < 8192 ? ((int)w, (int)h) : null;
    }

    internal static string RequireAppId(Dictionary<string, string> p, string project)
    {
        var id = p.GetValueOrDefault("OneAppId");
        if (string.IsNullOrEmpty(id))
        {
            throw new CliException("no_app_id", $"{Path.GetFileName(project)} sets no <OneAppId>. Add one, such as <OneAppId>org.example.Notes</OneAppId>: it names the app's desktop entry, icon and window.", 2);
        }

        CheckAppId(id);
        return id;
    }

    // A reverse-DNS name: two or more dot-separated parts of letters, digits, '-' and '_', none starting with a digit. It becomes a file name and
    // a bus name, so nothing else is allowed through.
    internal static void CheckAppId(string id)
    {
        var parts = id.Split('.');
        var ok = parts.Length >= 2 && id.Length <= 255;
        foreach (var part in parts)
        {
            ok &= part.Length > 0 && !char.IsAsciiDigit(part[0]) && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
        }

        if (!ok)
        {
            throw new CliException("bad_app_id", $"'{id}' is not a valid app id: use reverse-DNS such as org.example.Notes (letters, digits, '-' and '_' in each part, none starting with a digit).", 2);
        }
    }

    internal static string FindProject(string target)
    {
        if (File.Exists(target))
        {
            return Path.GetFullPath(target);
        }

        if (Directory.Exists(target))
        {
            var found = Directory.GetFiles(target, "*.csproj");
            return found.Length == 1
                ? Path.GetFullPath(found[0])
                : throw new CliException("usage", $"'{target}' holds {found.Length} project files; name the one to install.", 2);
        }

        throw new CliException("usage", $"'{target}' is not a project file or a folder.", 2);
    }

    internal static async Task<Dictionary<string, string>> ReadProperties(string project, params string[] more)
    {
        var start = new ProcessStartInfo(DotnetHost.Path()) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "msbuild", project, "-nologo", "-getProperty:" + string.Join(',', Properties.Concat(more).Distinct(StringComparer.Ordinal)), "-getItem:OneAppUrlScheme,OneAppDocumentType,OneAppPermissionUsage,OnePlatformFirebaseLibrary" })
        {
            start.ArgumentList.Add(a);
        }

        using var process = Process.Start(start) ?? throw new CliException("launch_failed", "dotnet could not be started.");
        var output = await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
        var error = await process.StandardError.ReadToEndAsync().ConfigureAwait(false);
        await process.WaitForExitAsync().ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            throw new CliException("evaluate_failed", "dotnet msbuild could not read the project: " + (error + output).Trim(), 1);
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(output);
        foreach (var prop in doc.RootElement.GetProperty("Properties").EnumerateObject())
        {
            result[prop.Name] = prop.Value.GetString() ?? "";
        }

        // Items fold into two entries so every packager reads one dictionary: schemes join the OneAppUrlSchemes property, usage becomes Kind=Description lines.
        if (doc.RootElement.TryGetProperty("Items", out var items))
        {
            var schemes = new List<string>();
            if (result.GetValueOrDefault(Declarations.SchemesProperty) is { Length: > 0 } declared)
            {
                schemes.Add(declared);
            }

            if (items.TryGetProperty("OneAppUrlScheme", out var schemeItems))
            {
                schemes.AddRange(schemeItems.EnumerateArray().Select(i => i.GetProperty("Identity").GetString() ?? ""));
            }

            result[Declarations.SchemesProperty] = string.Join(';', schemes);
            if (items.TryGetProperty("OneAppDocumentType", out var documentItems))
            {
                static string Field(JsonElement item, string name) => (item.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "").ReplaceLineEndings(" ").Replace('\t', ' ');
                result[Declarations.DocumentTypesKey] = string.Join('\n', documentItems.EnumerateArray().Select(i => string.Join('\t',
                    Field(i, "Identity"), Field(i, "MimeType"), Field(i, "Description"), Field(i, "Role"), Field(i, "Defines"), Field(i, "Uti"))));
            }

            if (items.TryGetProperty("OnePlatformFirebaseLibrary", out var firebase) && firebase.GetArrayLength() > 0)
            {
                result[Declarations.FirebaseKey] = "true";
            }

            if (items.TryGetProperty("OneAppPermissionUsage", out var usageItems))
            {
                result[Declarations.UsageKey] = string.Join('\n', usageItems.EnumerateArray().Select(i =>
                    (i.GetProperty("Identity").GetString() ?? "") + "=" + (i.TryGetProperty("Description", out var d) ? d.GetString() ?? "" : "").ReplaceLineEndings(" ")));
            }
        }

        return result;
    }

    internal static async Task<int> RunAsync(string program, List<string> arguments)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        foreach (var a in arguments)
        {
            start.ArgumentList.Add(a);
        }

        using var process = Process.Start(start) ?? throw new CliException("launch_failed", program + " could not be started.");
        await process.WaitForExitAsync().ConfigureAwait(false);
        return process.ExitCode;
    }

    /// <summary>
    /// A hint for a failed NativeAOT publish: MSBuild's <c>Exec</c> task runs a script it writes into the temporary folder, and on Linux and macOS it fails
    /// when that path has a space, which shows up as the platform linker "not found in PATH" although it is installed. Empty when the path is fine.
    /// </summary>
    internal static string TempSpaceHint() =>
        !OperatingSystem.IsWindows() && Path.GetTempPath().Contains(' ', StringComparison.Ordinal)
            ? $" The temporary folder '{Path.GetTempPath()}' has a space in its path, which makes MSBuild fail to find tools such as clang that are installed; set TMPDIR to a folder without spaces and run again."
            : string.Empty;

    internal static void MakeExecutable(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
        }
    }

    // The base directory the Desktop Entry and Icon Theme specs name: XDG_DATA_HOME, or ~/.local/share when unset or not absolute.
    internal static string DataHome()
    {
        var env = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrEmpty(env) && Path.IsPathRooted(env))
        {
            return env;
        }

        var home = Environment.GetEnvironmentVariable("HOME");
        if (string.IsNullOrEmpty(home))
        {
            throw new CliException("no_home", "Neither XDG_DATA_HOME nor HOME is set.", 2);
        }

        return Path.Combine(home, ".local", "share");
    }

    private static void EnsureLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new CliException("unsupported", "oneapp install writes freedesktop desktop entries, so it runs on Linux, macOS and Windows only.", 2);
        }
    }

    internal static string Json(params (string Name, string? Value)[] fields)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            foreach (var (name, value) in fields)
            {
                w.WriteString(name, value);
            }

            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
