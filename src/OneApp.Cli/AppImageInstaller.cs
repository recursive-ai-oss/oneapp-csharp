using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace OneApp.Cli;

/// <summary>
/// <c>oneapp install App.AppImage</c> on Linux: puts the file where the user keeps programs, and gives the desktop what an AppImage cannot give
/// itself, a launcher entry and an icon in the icon theme (the menu shows a generic icon without it).
/// </summary>
/// <remarks>
/// The AppImage specification leaves integration to a helper. This one asks the image for its own desktop entry and icon with
/// <c>--appimage-extract</c> (the runtime unpacks them without FUSE), rewrites <c>Exec</c> to the installed file and records that file in
/// <c>X-OneApp-AppImage</c>, so <c>oneapp uninstall</c> removes exactly what was added. Installing a newer image over an older one replaces the
/// file by rename, so a running copy keeps working and the user's data, which lives in the user's own folders, is not touched.
/// </remarks>
internal static class AppImageInstaller
{
    internal const string InstalledKey = "X-OneApp-AppImage";

    public static async Task<int> InstallAsync(CliArgs args, string image)
    {
        var data = Installer.DataHome();
        var prefix = Path.GetFullPath(args.Option("prefix") ?? Path.Combine(Home(), "Applications"));
        var work = Path.Combine(prefix, ".oneapp-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            CheckImage(image);
            var staged = Path.Combine(work, "image.AppImage");
            File.Copy(image, staged);
            Installer.MakeExecutable(staged);

            var desktopText = await File.ReadAllTextAsync(await ExtractAsync(staged, work, "*.desktop").ConfigureAwait(false)).ConfigureAwait(false);
            var entry = DesktopFile.Parse(desktopText);
            var appId = entry.Get("StartupWMClass") ?? entry.Id;
            var name = entry.Get("Name") ?? appId;
            Installer.CheckAppId(appId);
            var version = entry.Get("X-AppImage-Version") ?? "";

            var target = Path.Combine(prefix, FileName(name) + ".AppImage");
            var desktopPath = Path.Combine(data, "applications", appId + ".desktop");
            var previous = File.Exists(desktopPath) ? DesktopFile.Parse(File.ReadAllText(desktopPath)).Get("X-AppImage-Version") : null;

            string? iconPath = null;
            if (entry.Get("Icon") is { Length: > 0 } iconName && !iconName.Contains('/', StringComparison.Ordinal))
            {
                iconPath = await InstallIconAsync(staged, work, data, iconName, appId).ConfigureAwait(false);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(desktopPath)!);
            var rewritten = entry.Rewrite(Installer.ExecQuote(target) + " %U", target);
            File.WriteAllText(desktopPath, rewritten, new UTF8Encoding(false));
            var ownMimes = new List<string>();
            try
            {
                var mimeXml = await File.ReadAllTextAsync(await ExtractAsync(staged, work, MimePackageName("*")).ConfigureAwait(false)).ConfigureAwait(false);
                var package = Installer.MimePackagePath(data, appId);
                Directory.CreateDirectory(Path.GetDirectoryName(package)!);
                File.WriteAllText(package, mimeXml, new UTF8Encoding(false));
                ownMimes.AddRange(DefinedMimeTypes(mimeXml));
                await Installer.RefreshDesktopDatabasesAsync(data).ConfigureAwait(false);
            }
            catch (CliException)
            {
                // An image that defines no types of its own carries no such file.
            }

            Declarations.SetLinuxDefaults(Declarations.MimeAppsPath(), appId + ".desktop", [.. Declarations.SchemesOfDesktopEntry(rewritten).Select(s => "x-scheme-handler/" + s), .. ownMimes]);

            // A rename within one folder is atomic and leaves a running copy of the old file alone.
            File.Move(staged, target, overwrite: true);
            Console.Out.WriteLine(Installer.Json(("appId", appId), ("version", version), ("previousVersion", previous), ("file", target), ("desktopFile", desktopPath), ("icon", iconPath)));
            return 0;
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    /// <summary>The image file an install recorded in the desktop entry, or null.</summary>
    internal static string? RecordedImage(string desktopFile) =>
        File.Exists(desktopFile) ? DesktopFile.Parse(File.ReadAllText(desktopFile)).Get(InstalledKey) : null;

    /// <summary>The name of the shared-mime-info package inside an image: at the top, beside the desktop entry, so it can be read without unpacking folders.</summary>
    internal static string MimePackageName(string appId) => appId + ".mime.xml";

    /// <summary>The media types a shared-mime-info package defines. The text comes from inside an image, so DTDs are refused and a malformed file yields none.</summary>
    internal static IReadOnlyList<string> DefinedMimeTypes(string xml)
    {
        try
        {
            var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = System.Xml.XmlReader.Create(new StringReader(xml), settings);
            return [.. System.Xml.Linq.XDocument.Load(reader).Descendants().Where(e => e.Name.LocalName == "mime-type").Select(e => (string?)e.Attribute("type")).OfType<string>().Where(t => t.Length > 0)];
        }
        catch (System.Xml.XmlException)
        {
            return [];
        }
    }

    private static string Home() =>
        Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } h ? h : throw new CliException("no_home", "HOME is not set.", 2);

    // Type 2 images are ELF files with "AI" and 2 at offset 8 of the identification bytes (AppImage specification, "Type 2 image format").
    private static void CheckImage(string path)
    {
        var head = new byte[11];
        using var f = File.OpenRead(path);
        if (f.Read(head) < 11 || head[0] != 0x7f || head[1] != (byte)'E' || head[8] != (byte)'A' || head[9] != (byte)'I' || head[10] != 2)
        {
            throw new CliException("not_appimage", $"'{path}' is not a type 2 AppImage.", 2);
        }
    }

    // The runtime unpacks the files matching the pattern into ./squashfs-root, in the working folder, without mounting the image.
    private static async Task<string> ExtractAsync(string image, string work, string pattern)
    {
        var start = new ProcessStartInfo(image) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = work };
        start.ArgumentList.Add("--appimage-extract");
        start.ArgumentList.Add(pattern);
        using var process = Process.Start(start) ?? throw new CliException("launch_failed", "The AppImage could not be started.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().ConfigureAwait(false);
        _ = await output.ConfigureAwait(false);
        var root = Path.Combine(work, "squashfs-root");
        var found = Directory.Exists(root) ? Directory.EnumerateFiles(root, pattern, SearchOption.TopDirectoryOnly).FirstOrDefault() : null;
        return process.ExitCode == 0 && found is not null
            ? found
            : throw new CliException("appimage_unreadable", $"The AppImage has no '{pattern}' to read ({(await error.ConfigureAwait(false)).Trim()}).", 1);
    }

    private static async Task<string?> InstallIconAsync(string image, string work, string data, string iconName, string appId)
    {
        foreach (var ext in new[] { ".png", ".svg" })
        {
            string file;
            try
            {
                file = await ExtractAsync(image, work, iconName + ext).ConfigureAwait(false);
            }
            catch (CliException)
            {
                continue;
            }

            var bytes = await File.ReadAllBytesAsync(file).ConfigureAwait(false);
            string folder;
            if (ext == ".svg")
            {
                folder = "scalable";
            }
            else
            {
                var (w, h) = Installer.PngSize(bytes) ?? throw new CliException("icon_invalid", "The AppImage's icon is not a PNG.", 1);
                folder = $"{w.ToString(CultureInfo.InvariantCulture)}x{h.ToString(CultureInfo.InvariantCulture)}";
            }

            var dir = Path.Combine(data, "icons", "hicolor", folder, "apps");
            Directory.CreateDirectory(dir);
            var target = Path.Combine(dir, appId + ext);
            await File.WriteAllBytesAsync(target, bytes).ConfigureAwait(false);
            return target;
        }

        return null;
    }

    private static string FileName(string name)
    {
        var clean = new string([.. name.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or ' ')]).Trim();
        return clean.Length > 0 ? clean.Replace(' ', '_') : "App";
    }
}

/// <summary>The few keys of a desktop entry's main group that the installer reads and rewrites (Desktop Entry Specification).</summary>
internal sealed class DesktopFile
{
    private readonly List<string> _lines;

    private DesktopFile(List<string> lines) => _lines = lines;

    /// <summary>The Icon key, which is the app id for an image this tool made; a stand-in name when there is none.</summary>
    public string Id => Get("Icon") ?? "app";

    public static DesktopFile Parse(string text) => new(text.Replace("\r", "", StringComparison.Ordinal).Split('\n').ToList());

    /// <summary>The value of a key in the <c>[Desktop Entry]</c> group, or null.</summary>
    public string? Get(string key)
    {
        var inGroup = false;
        foreach (var line in _lines)
        {
            if (line.StartsWith('['))
            {
                inGroup = line == "[Desktop Entry]";
            }
            else if (inGroup && line.StartsWith(key + "=", StringComparison.Ordinal))
            {
                return line[(key.Length + 1)..];
            }
        }

        return null;
    }

    /// <summary>The entry with <c>Exec</c> (and <c>TryExec</c>, which would name the program inside the image) replaced, and the installed file recorded.</summary>
    public string Rewrite(string exec, string installedFile)
    {
        var sb = new StringBuilder();
        var inGroup = false;
        foreach (var line in _lines)
        {
            if (line.StartsWith('['))
            {
                inGroup = line == "[Desktop Entry]";
                sb.Append(line).Append('\n');
                if (inGroup)
                {
                    sb.Append("Exec=").Append(exec).Append('\n');
                    sb.Append(AppImageInstaller.InstalledKey).Append('=').Append(installedFile).Append('\n');
                }

                continue;
            }

            if (inGroup && (line.StartsWith("Exec=", StringComparison.Ordinal) || line.StartsWith("TryExec=", StringComparison.Ordinal) || line.StartsWith(AppImageInstaller.InstalledKey + "=", StringComparison.Ordinal)))
            {
                continue;
            }

            if (line.Length > 0)
            {
                sb.Append(line).Append('\n');
            }
        }

        return sb.ToString();
    }
}
