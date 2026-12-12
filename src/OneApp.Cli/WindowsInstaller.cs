using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using OneApp.Cli.Packaging;

namespace OneApp.Cli;

/// <summary>
/// <c>oneapp install</c> and <c>uninstall</c> on Windows, for the current user, with no administrator rights.
/// </summary>
/// <remarks>
/// With a signing certificate configured the app is packaged as a signed MSIX and installed with <c>Add-AppxPackage</c>: Windows gives it a
/// Start-menu entry, an Apps &amp; features entry and a clean removal, and it keeps its own identity. Windows installs only signed packages,
/// and the certificate must be trusted on the machine (a certificate from a certificate authority is; a self-signed one has to be added to
/// the computer's Trusted People store first).
/// Without a certificate there is no package. The published app goes in <c>%LOCALAPPDATA%\Programs\ID</c>, a shortcut in the Start menu's
/// Programs folder and an Uninstall entry under <c>HKCU</c>, which is what a classic per-user installer writes; Windows shows both in the
/// Start menu and in Apps &amp; features. Nothing in that path needs a signature, so a developer can try the app straight away.
/// </remarks>
internal static class WindowsInstaller
{
    private const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";

    [SupportedOSPlatform("windows")]
    public static async Task<int> InstallAsync(CliArgs args)
    {
        var project = Installer.FindProject(args.Word(1, "project file or folder"));
        var projectDir = Path.GetDirectoryName(project)!;
        var p = await Installer.ReadProperties(project, [.. Packager.ExtraProperties, .. Packager.MsixProperties, .. SigningConfig.ProjectProperties]).ConfigureAwait(false);
        var appId = Installer.RequireAppId(p, project);
        var signing = SigningConfig.ForCommand(args, p, projectDir).Windows();
        return signing is not null && !args.Flag("unpackaged")
            ? await InstallPackageAsync(args, project, appId).ConfigureAwait(false)
            : await InstallFilesAsync(args, project, projectDir, p, appId).ConfigureAwait(false);
    }

    private static async Task<int> InstallPackageAsync(CliArgs args, string project, string appId)
    {
        var work = Path.Combine(Path.GetTempPath(), "oneapp-install-" + Guid.NewGuid().ToString("N"));
        try
        {
            var r = await Packager.BuildMsixAsync(args, project, work).ConfigureAwait(false);
            var script = InstallScript(r.File, appId);
            var (code, output, error) = await PowerShell(script).ConfigureAwait(false);
            if (code != 0)
            {
                throw new CliException("msix_install_failed", "Add-AppxPackage failed: " + Short(error + output) + " If it says the certificate is not trusted, add the signing certificate to the computer's Trusted People store (a certificate from a certificate authority needs nothing); install from the user's own desktop session, not a remote shell.", 1);
            }

            Console.Out.WriteLine(Installer.Json(("appId", appId), ("mode", "msix"), ("package", output.Trim()), ("signed", r.Signed ? "true" : "false"), ("timestamped", r.Timestamped ? "true" : "false")));
            return 0;
        }
        finally
        {
            if (Directory.Exists(work))
            {
                Directory.Delete(work, recursive: true);
            }
        }
    }

    /// <summary>
    /// The PowerShell that installs a package and prints its full name. <c>-ForceApplicationShutdown</c> lets an upgrade go ahead while the
    /// installed version is running (without it Windows refuses with 0x80073D02, "resources it modifies are currently in use"); the app is
    /// closed and the new version is in place when the command returns. <c>-ForceUpdateFromAnyVersion</c> allows installing over a version with
    /// the same or a higher number, so re-running an install of the same project always works.
    /// </summary>
    internal static string InstallScript(string msixFile, string appId) =>
        $"$ErrorActionPreference = 'Stop'; Add-AppxPackage -Path '{msixFile.Replace("'", "''", StringComparison.Ordinal)}' -ForceApplicationShutdown -ForceUpdateFromAnyVersion; (Get-AppxPackage -Name '{appId.Replace("'", "''", StringComparison.Ordinal)}' | Select-Object -First 1).PackageFullName";

    [SupportedOSPlatform("windows")]
    private static async Task<int> InstallFilesAsync(CliArgs args, string project, string projectDir, Dictionary<string, string> p, string appId)
    {
        CheckSchemesFree(appId, Declarations.Schemes(p));
        var name = p.GetValueOrDefault("AssemblyName") is { Length: > 0 } an ? an : Path.GetFileNameWithoutExtension(project);
        var display = FileName(p.GetValueOrDefault("OneAppName") is { Length: > 0 } dn ? dn : appId[(appId.LastIndexOf('.') + 1)..]);
        var version = p.GetValueOrDefault("OneAppVersion") is { Length: > 0 } v ? v : "1.0.0";
        var rid = args.Option("rid") ?? "win-" + (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64");
        var dir = InstallDirectory(appId);
        var stage = Path.Combine(Path.GetTempPath(), "oneapp-stage-" + Guid.NewGuid().ToString("N"));
        try
        {
            var publish = new List<string> { "publish", project, "-c", args.Option("configuration") ?? "Release", "-r", rid, "-o", stage, "--nologo", "-v", "quiet", "-clp:NoSummary", "-p:DebugType=None" };
            if (args.Flag("no-aot"))
            {
                publish.AddRange(["-p:PublishAot=false", "--self-contained"]);
            }

            var code = await Installer.RunAsync(DotnetHost.Path(), publish).ConfigureAwait(false);
            if (code != 0)
            {
                throw new CliException("publish_failed", $"dotnet publish failed with exit code {code}.", 1);
            }

            var exeName = name + ".exe";
            if (!File.Exists(Path.Combine(stage, exeName)))
            {
                throw new CliException("publish_failed", $"The publish folder has no '{exeName}' program.", 1);
            }

            await RemoveAsync(appId, display: null).ConfigureAwait(false);
            Directory.CreateDirectory(Path.GetDirectoryName(dir)!);
            try
            {
                Directory.Move(stage, dir);
            }
            catch (IOException ex)
            {
                throw new CliException("install_failed", $"'{dir}' could not be replaced ({ex.Message}); close the app and try again.", 1);
            }
        }
        finally
        {
            if (Directory.Exists(stage))
            {
                Directory.Delete(stage, recursive: true);
            }
        }

        var exe = Path.Combine(dir, name + ".exe");
        string? icon = null;
        if (p.GetValueOrDefault("OneAppIcon") is { Length: > 0 } iconProperty)
        {
            var source = Path.GetFullPath(Path.Combine(projectDir, iconProperty));
            if (!File.Exists(source))
            {
                throw new CliException("icon_missing", $"OneAppIcon points at '{source}', which does not exist.", 2);
            }

            var ico = IcoFromPng(File.ReadAllBytes(source));
            if (ico is not null)
            {
                icon = Path.Combine(dir, appId + ".ico");
                File.WriteAllBytes(icon, ico);
            }
        }

        var shortcut = ShortcutPath(display);
        var uninstall = Path.Combine(dir, "uninstall.ps1");
        File.WriteAllText(uninstall, UninstallScript(appId, dir, shortcut), new UTF8Encoding(true));
        var (shortcutCode, shortcutOutput, shortcutError) = await PowerShell(ShortcutScript(shortcut, exe, dir, icon ?? exe, p.GetValueOrDefault("OneAppComment") ?? "")).ConfigureAwait(false);
        if (shortcutCode != 0)
        {
            throw new CliException("install_failed", "The Start-menu shortcut could not be made: " + Short(shortcutError + shortcutOutput), 1);
        }

        long bytes = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(UninstallRoot + appId))
        {
            key.SetValue("DisplayName", display);
            key.SetValue("DisplayVersion", version);
            key.SetValue("Publisher", p.GetValueOrDefault("OneAppPublisherName") ?? "");
            key.SetValue("InstallLocation", dir);
            key.SetValue("DisplayIcon", icon ?? exe);
            key.SetValue("UninstallString", UninstallCommand(uninstall));
            key.SetValue("NoModify", 1, Microsoft.Win32.RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, Microsoft.Win32.RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, bytes / 1024), Microsoft.Win32.RegistryValueKind.DWord);
        }

        var schemes = Declarations.Schemes(p);
        WriteSchemes(appId, display, exe, schemes);
        var documents = Declarations.DocumentTypes(p);
        WriteDocumentTypes(appId, display, exe, documents);

        Console.Out.WriteLine(Installer.Json(("appId", appId), ("mode", "files"), ("urlSchemes", string.Join(';', schemes)), ("dir", dir), ("exec", exe), ("shortcut", shortcut), ("uninstallKey", @"HKCU\" + UninstallRoot + appId), ("signed", "false")));
        return 0;
    }

    public static async Task<int> UninstallAsync(CliArgs args)
    {
        var target = args.Word(1, "app id, project file or folder");
        var appId = target;
        if (File.Exists(target) || Directory.Exists(target))
        {
            var project = Installer.FindProject(target);
            appId = Installer.RequireAppId(await Installer.ReadProperties(project).ConfigureAwait(false), project);
        }

        Installer.CheckAppId(appId);
        var removed = await RemoveAsync(appId, display: null).ConfigureAwait(false);
        Console.Out.WriteLine(Installer.Json(("appId", appId), ("removed", string.Join('\n', removed))));
        return removed.Count > 0 ? 0 : 1;
    }

    // Removes what either install mode left: the MSIX package, and the folder, shortcut and Uninstall entry of the files mode.
    private static async Task<List<string>> RemoveAsync(string appId, string? display)
    {
        var removed = new List<string>();
        var (code, output, error) = await PowerShell($"$p = Get-AppxPackage -Name '{appId}'; foreach ($x in $p) {{ Remove-AppxPackage -Package $x.PackageFullName -ErrorAction Stop; $x.PackageFullName }}").ConfigureAwait(false);
        if (code != 0)
        {
            throw new CliException("uninstall_failed", "Remove-AppxPackage failed: " + Short(error + output), 1);
        }

        removed.AddRange(output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        if (!OperatingSystem.IsWindows())
        {
            return removed;
        }

        RemoveFiles(appId, display, removed);
        return removed;
    }

    [SupportedOSPlatform("windows")]
    private static void RemoveFiles(string appId, string? display, List<string> removed)
    {
        string? shortcutName = display;
        using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UninstallRoot + appId))
        {
            shortcutName ??= key?.GetValue("DisplayName") as string;
        }

        if (shortcutName is not null)
        {
            var shortcut = ShortcutPath(FileName(shortcutName));
            if (File.Exists(shortcut))
            {
                File.Delete(shortcut);
                removed.Add(shortcut);
            }
        }

        var dir = InstallDirectory(appId);
        if (Directory.Exists(dir))
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException ex)
            {
                throw new CliException("uninstall_failed", $"'{dir}' could not be removed ({ex.Message}); close the app and try again.", 1);
            }

            removed.Add(dir);
        }

        RemoveDocumentTypes(appId);
        RemoveSchemes(appId, removed);
        using var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UninstallRoot.TrimEnd('\\'), writable: true);
        if (root?.OpenSubKey(appId) is { } existing)
        {
            existing.Dispose();
            root.DeleteSubKeyTree(appId);
            removed.Add(@"HKCU\" + UninstallRoot + appId);
        }
    }

    private const string ClassesRoot = @"Software\Classes\";
    private const string SchemeMarker = "OneAppId";

    // A scheme another program registered is not ours to take over: the install stops before it changes anything.
    [SupportedOSPlatform("windows")]
    private static void CheckSchemesFree(string appId, IReadOnlyList<string> schemes)
    {
        foreach (var scheme in schemes)
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ClassesRoot + scheme);
            if (key is not null && !string.Equals(key.GetValue(SchemeMarker) as string, appId, StringComparison.Ordinal))
            {
                throw new CliException("scheme_taken", $"The URL scheme '{scheme}' is already registered to another program for this user; remove it there or pick another OneAppUrlScheme.", 1);
            }
        }
    }

    // The per-user registration of a URL scheme (Registering an Application to a URI Scheme): the key, its URL Protocol value and the open command.
    // The marker value says the key is this app's, so removal never touches another program's.
    [SupportedOSPlatform("windows")]
    private static void WriteSchemes(string appId, string display, string exe, IReadOnlyList<string> schemes)
    {
        foreach (var scheme in schemes)
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(ClassesRoot + scheme);
            key.SetValue("", "URL:" + display);
            key.SetValue("URL Protocol", "");
            key.SetValue(SchemeMarker, appId);
            using var command = key.CreateSubKey(@"shell\open\command");
            command.SetValue("", $"\"{exe}\" \"%1\"");
        }
    }

    private const string ExtensionsMarker = "OneAppExtensions";

    // File types, per user (Programs and file types: a program id with an open command, listed under each extension's OpenWithProgids). The program is
    // always offered in Open with; it becomes the default only for an extension nobody else has claimed, so the person's own choice stays.
    [SupportedOSPlatform("windows")]
    private static void WriteDocumentTypes(string appId, string display, string exe, IReadOnlyList<Declarations.DocType> documents)
    {
        if (documents.Count == 0)
        {
            return;
        }

        var progId = appId + ".document";
        using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(ClassesRoot + progId))
        {
            key.SetValue("", display);
            key.SetValue(SchemeMarker, appId);
            key.SetValue(ExtensionsMarker, string.Join(';', documents.Select(d => "." + d.Extension)));
            using var icon = key.CreateSubKey("DefaultIcon");
            icon.SetValue("", $"\"{exe}\",0");
            using var command = key.CreateSubKey(@"shell\open\command");
            command.SetValue("", $"\"{exe}\" \"%1\"");
        }

        foreach (var d in documents)
        {
            using var ext = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(ClassesRoot + "." + d.Extension);
            using (var withProgIds = ext.CreateSubKey("OpenWithProgids"))
            {
                withProgIds.SetValue(progId, "");
            }

            if (string.IsNullOrEmpty(ext.GetValue("") as string))
            {
                ext.SetValue("", progId);
                ext.SetValue("Content Type", d.MimeType);
            }
        }

    }

    [SupportedOSPlatform("windows")]
    private static void RemoveDocumentTypes(string appId)
    {
        var progId = appId + ".document";
        string[] extensions;
        using (var prog = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ClassesRoot + progId))
        {
            if (prog is null || !string.Equals(prog.GetValue(SchemeMarker) as string, appId, StringComparison.Ordinal))
            {
                return;
            }

            extensions = ((prog.GetValue(ExtensionsMarker) as string) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        }

        foreach (var e in extensions)
        {
            bool empty;
            using (var ext = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ClassesRoot + e, writable: true))
            {
                if (ext is null)
                {
                    continue;
                }

                using (var withProgIds = ext.OpenSubKey("OpenWithProgids", writable: true))
                {
                    withProgIds?.DeleteValue(progId, throwOnMissingValue: false);
                    if (withProgIds is { ValueCount: 0, SubKeyCount: 0 })
                    {
                        ext.DeleteSubKey("OpenWithProgids", throwOnMissingSubKey: false);
                    }
                }

                if (string.Equals(ext.GetValue("") as string, progId, StringComparison.Ordinal))
                {
                    ext.DeleteValue("", throwOnMissingValue: false);
                    ext.DeleteValue("Content Type", throwOnMissingValue: false);
                }

                // A key this install made and nothing else uses goes away with it; one that holds anything else (another program's choice) stays.
                empty = ext.ValueCount == 0 && ext.SubKeyCount == 0;
            }

            if (empty)
            {
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(ClassesRoot + e, throwOnMissingSubKey: false);
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private static void RemoveSchemes(string appId, List<string> removed)
    {
        using var classes = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ClassesRoot.TrimEnd('\\'), writable: true);
        if (classes is null)
        {
            return;
        }

        foreach (var name in classes.GetSubKeyNames())
        {
            bool ours;
            using (var key = classes.OpenSubKey(name))
            {
                ours = string.Equals(key?.GetValue(SchemeMarker) as string, appId, StringComparison.Ordinal);
            }

            if (ours)
            {
                classes.DeleteSubKeyTree(name);
                removed.Add(@"HKCU\" + ClassesRoot + name);
            }
        }
    }

    internal static string InstallDirectory(string appId) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", appId);

    internal static string ShortcutPath(string display) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), display + ".lnk");

    // A file name from a display name: what a path cannot hold is removed.
    internal static string FileName(string name)
    {
        var clean = new string([.. name.Where(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) < 0)]).Trim();
        return clean.Length > 0 ? clean : "App";
    }

    internal static string UninstallCommand(string script) =>
        $"powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"";

    /// <summary>The script the Apps &amp; features Uninstall button runs: it removes the shortcut and the registry entry, then the folder once this script has exited.</summary>
    internal static string UninstallScript(string appId, string dir, string shortcut) =>
        $$"""
        $ErrorActionPreference = 'SilentlyContinue'
        Remove-Item -LiteralPath '{{Quote(shortcut)}}' -Force
        Remove-Item -LiteralPath 'HKCU:\{{UninstallRoot}}{{appId}}' -Recurse -Force
        Get-ChildItem -LiteralPath 'HKCU:\Software\Classes' | Where-Object { (Get-ItemProperty -LiteralPath $_.PSPath -Name OneAppId).OneAppId -eq '{{appId}}' } | Remove-Item -Recurse -Force
        # The folder holds this script, so it is removed by a process that starts after this one has ended.
        Start-Process -WindowStyle Hidden -FilePath cmd.exe -ArgumentList '/c ping -n 3 127.0.0.1 >nul & rmdir /s /q "{{Quote(dir)}}"'

        """;

    /// <summary>The script that makes the Start-menu shortcut (a .lnk is a shell object the system's own scripting host writes).</summary>
    internal static string ShortcutScript(string shortcut, string target, string workingDirectory, string icon, string description) =>
        $$"""
        $ErrorActionPreference = 'Stop'
        New-Item -ItemType Directory -Force -Path (Split-Path -LiteralPath '{{Quote(shortcut)}}') | Out-Null
        $s = (New-Object -ComObject WScript.Shell).CreateShortcut('{{Quote(shortcut)}}')
        $s.TargetPath = '{{Quote(target)}}'
        $s.WorkingDirectory = '{{Quote(workingDirectory)}}'
        $s.IconLocation = '{{Quote(icon)}}'
        $s.Description = '{{Quote(description)}}'
        $s.Save()
        """;

    private static string Quote(string s) => s.Replace("'", "''", StringComparison.Ordinal);

    /// <summary>An .ico holding the PNG as is (the format allows a PNG image from Windows Vista on), or null when the PNG is over 256 pixels or not a PNG.</summary>
    internal static byte[]? IcoFromPng(byte[] png)
    {
        if (Installer.PngSize(png) is not { } size || size.Width > 256 || size.Height > 256)
        {
            return null;
        }

        var ico = new byte[22 + png.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(2), 1); // type: icon
        BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(4), 1); // one image
        ico[6] = (byte)(size.Width == 256 ? 0 : size.Width);
        ico[7] = (byte)(size.Height == 256 ? 0 : size.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(10), 1); // planes
        BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(12), 32); // bits per pixel
        BinaryPrimitives.WriteUInt32LittleEndian(ico.AsSpan(14), (uint)png.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(ico.AsSpan(18), 22);
        png.CopyTo(ico.AsSpan(22));
        return ico;
    }

    private static string Short(string text)
    {
        var t = text.Trim();
        return t.Length <= 800 ? t : t[..800] + "…";
    }

    // The system's own Windows PowerShell runs a script; -EncodedCommand carries it without any quoting.
    private static async Task<(int Code, string Output, string Error)> PowerShell(string script)
    {
        script = "$ProgressPreference = 'SilentlyContinue'\n" + script;
        var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
        {
            start.ArgumentList.Add(a);
        }

        try
        {
            using var process = Process.Start(start) ?? throw new CliException("launch_failed", "powershell.exe could not be started.");
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync().ConfigureAwait(false);
            return (process.ExitCode, (await output.ConfigureAwait(false)).Replace("\r\n", "\n", StringComparison.Ordinal), (await error.ConfigureAwait(false)).Replace("\r\n", "\n", StringComparison.Ordinal));
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new CliException("launch_failed", $"powershell.exe could not be started ({ex.Message}); oneapp install uses Windows PowerShell for the Start-menu entry.", 1);
        }
    }
}
