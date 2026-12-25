using Microsoft.Win32;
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
        var name = p.GetValueOrDefault("AssemblyName") is { Length: > 0 } an ? an : Path.GetFileNameWithoutExtension(project);
        var display = FileName(p.GetValueOrDefault("OneAppName") is { Length: > 0 } dn ? dn : appId[(appId.LastIndexOf('.') + 1)..]);
        var version = p.GetValueOrDefault("OneAppVersion") is { Length: > 0 } v ? v : "1.0.0";
        var rid = args.Option("rid") ?? "win-" + (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64");
        var dir = InstallDirectory(appId);
        var warnings = new List<string>();
        var hiding = new List<string>();
        var schemes = SchemesToWrite(Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine, appId, Declarations.Schemes(p), dir, name + ".exe", warnings.Add, hiding);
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
        File.WriteAllText(uninstall, UninstallScript(appId), new UTF8Encoding(true));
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

        WriteSchemes(Microsoft.Win32.Registry.CurrentUser, appId, display, exe, schemes);
        // Only now that the new version is in place: an install that fails or is cancelled while building leaves the app its schemes.
        GiveUpSchemes(Microsoft.Win32.Registry.CurrentUser, appId, dir, name + ".exe", hiding);
        var documents = Declarations.DocumentTypes(p);
        WriteDocumentTypes(Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine, appId, display, exe, documents);

        foreach (var warning in warnings)
        {
            Console.Error.WriteLine(warning);
        }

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

        RemoveDocumentTypes(Microsoft.Win32.Registry.CurrentUser, appId, dir);
        RemoveSchemes(Microsoft.Win32.Registry.CurrentUser, appId, dir, removed);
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

    // Beside the marker: what OnePlatform's run-time registration (UrlSchemes, DocumentTypes) records, under the same names.
    private const string SchemeCommand = "OnePlatformCommand";
    private const string ContentTypes = "OnePlatformContentTypes";
    private const string OpenCommand = @"shell\open\command";

    // Whether a key belongs to the installation in `dir`, so that it may be removed: it carries our id and it starts a program in that folder. The
    // marker alone does not say so, since a program that takes a key over can leave it there. A key without a command is one an install did not finish.
    [SupportedOSPlatform("windows")]
    private static bool IsOurs(RegistryKey key, string appId, string dir)
    {
        if (!string.Equals(key.GetValue(SchemeMarker) as string, appId, StringComparison.Ordinal))
        {
            return false;
        }

        using var command = key.OpenSubKey(OpenCommand);
        // Windows prefers DelegateExecute to the command beside it.
        return command?.GetValue("DelegateExecute") is null && (command?.GetValue("") is not string line || IsInside(line, dir));
    }

    private static bool IsInside(string command, string dir) => command.StartsWith("\"" + dir + "\\", StringComparison.OrdinalIgnoreCase);

    // Installing may also take over the app's own run-time registration of a copy that runs elsewhere, by the rule OnePlatform uses: the command it
    // recorded, or a program of the same file name that is gone or that wrote the key the way OnePlatform 1.6.2 and earlier did.
    [SupportedOSPlatform("windows")]
    private static bool MayTake(RegistryKey key, string appId, string dir, string exeName)
    {
        if (IsOurs(key, appId, dir))
        {
            return true;
        }

        using var command = key.OpenSubKey(OpenCommand);
        if (!string.Equals(key.GetValue(SchemeMarker) as string, appId, StringComparison.Ordinal) || command?.GetValue("DelegateExecute") is not null
            || command?.GetValue("") is not string line)
        {
            return false;
        }

        var recorded = key.GetValue(SchemeCommand) as string;
        if (line == recorded)
        {
            return true;
        }

        if (line is not ['"', ..] || line.IndexOf('"', 1) is not (> 1 and var end))
        {
            return false;
        }

        var program = line[1..end];
        using var icon = key.OpenSubKey("DefaultIcon");
        return program[(program.LastIndexOf('\\') + 1)..].Equals(exeName, StringComparison.OrdinalIgnoreCase)
            && (!File.Exists(program) || recorded is null && icon?.GetValue("") as string == line[..(end + 1)] + ",0");
    }

    // The schemes the install writes. A key without our marker is another program's and stops the install before it changes anything. A scheme
    // held in another way (registered for all users, where a per-user key would take its place, or taken over with our marker left on it) is
    // skipped with a warning and left as it is: the app still installs. `hiding` collects the skipped ones where the app's own per-user key takes
    // the place of a registration for all users; GiveUpSchemes removes those.
    [SupportedOSPlatform("windows")]
    internal static IReadOnlyList<string> SchemesToWrite(RegistryKey user, RegistryKey machine, string appId, IReadOnlyList<string> schemes, string dir, string exeName, Action<string> warn, ICollection<string> hiding)
    {
        var free = new List<string>();
        foreach (var scheme in schemes)
        {
            string? holder = null;
            using var key = user.OpenSubKey(ClassesRoot + scheme);
            if (key is not null)
            {
                if (!string.Equals(key.GetValue(SchemeMarker) as string, appId, StringComparison.Ordinal))
                {
                    throw new CliException("scheme_taken", $"The URL scheme '{scheme}' is already registered to another program for this user; remove it there or pick another OneAppUrlScheme.", 1);
                }

                if (!MayTake(key, appId, dir, exeName))
                {
                    holder = "this user";
                }
                else if (HeldForAllUsers(machine, scheme, dir) && HasHandler(machine, scheme))
                {
                    holder = "all users";
                    hiding.Add(scheme);
                }
            }
            else if (HeldForAllUsers(machine, scheme, dir))
            {
                holder = "all users";
            }

            if (holder is null)
            {
                free.Add(scheme);
            }
            else
            {
                warn($"warning: the URL scheme '{scheme}' was not registered: another program holds it for {holder}. The app is installed; '{scheme}:' links keep opening that program.");
            }
        }

        return free;
    }

    // A registration for all users that does not start a program in this app's folder: a per-user key would take its place.
    [SupportedOSPlatform("windows")]
    private static bool HeldForAllUsers(RegistryKey machine, string scheme, string dir)
    {
        using var shared = machine.OpenSubKey(ClassesRoot + scheme);
        using var command = shared?.OpenSubKey(OpenCommand);
        return shared is { ValueCount: > 0 } or { SubKeyCount: > 0 } && !(command?.GetValue("") is string line && IsInside(line, dir));
    }

    // Whether opening a link of the key starts anything. Hiding a key that does not, a leftover say, takes nothing from anyone.
    [SupportedOSPlatform("windows")]
    private static bool HasHandler(RegistryKey machine, string scheme)
    {
        using var command = machine.OpenSubKey(ClassesRoot + scheme + @"\" + OpenCommand);
        return command?.GetValue("") is string { Length: > 0 } || command?.GetValue("DelegateExecute") is not null;
    }

    // Removes the app's own keys that hide another program's registration for all users. Each is looked at again, since building took a while.
    [SupportedOSPlatform("windows")]
    internal static void GiveUpSchemes(RegistryKey user, string appId, string dir, string exeName, IEnumerable<string> schemes)
    {
        foreach (var scheme in schemes)
        {
            bool ours;
            using (var key = user.OpenSubKey(ClassesRoot + scheme))
            {
                ours = key is not null && MayTake(key, appId, dir, exeName);
            }

            if (ours)
            {
                user.DeleteSubKeyTree(ClassesRoot + scheme, throwOnMissingSubKey: false);
            }
        }
    }

    // The per-user registration of a URL scheme (Registering an Application to a URI Scheme): the key, its URL Protocol value and the open command.
    // The marker value and a command in the install folder say the key is this app's.
    [SupportedOSPlatform("windows")]
    internal static void WriteSchemes(RegistryKey user, string appId, string display, string exe, IReadOnlyList<string> schemes)
    {
        foreach (var scheme in schemes)
        {
            using var key = user.CreateSubKey(ClassesRoot + scheme);
            key.SetValue("", "URL:" + display);
            key.SetValue("URL Protocol", "");
            key.SetValue(SchemeMarker, appId);
            // What a run-time registration of another copy left would name that copy.
            key.DeleteValue(SchemeCommand, throwOnMissingValue: false);
            using (var icon = key.OpenSubKey("DefaultIcon", writable: true))
            {
                icon?.SetValue("", $"\"{exe}\",0");
            }

            using var command = key.CreateSubKey(OpenCommand);
            command.SetValue("", $"\"{exe}\" \"%1\"");
        }
    }

    private const string ExtensionsMarker = "OneAppExtensions";

    // File types, per user (Programs and file types: a program id with an open command, listed under each extension's OpenWithProgids). The program is
    // always offered in Open with; it becomes the default only for an extension nobody has claimed, for this user or for all users, and it sets a
    // Content Type only where there is none. What it set is recorded, so that removal takes back that and nothing else.
    [SupportedOSPlatform("windows")]
    internal static void WriteDocumentTypes(RegistryKey user, RegistryKey machine, string appId, string display, string exe, IReadOnlyList<Declarations.DocType> documents)
    {
        if (documents.Count == 0)
        {
            return;
        }

        var progId = appId + ".document";
        var contentTypes = new List<string>();
        using var prog = user.CreateSubKey(ClassesRoot + progId);
        // A run-time registration may have recorded some already; those are still ours.
        contentTypes.AddRange((prog.GetValue(ContentTypes) as string ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries));
        prog.SetValue(ContentTypes, string.Join(';', contentTypes));
        prog.SetValue("", display);
        prog.SetValue(SchemeMarker, appId);
        prog.SetValue(ExtensionsMarker, string.Join(';', documents.Select(d => "." + d.Extension)));
        using (var icon = prog.CreateSubKey("DefaultIcon"))
        {
            icon.SetValue("", $"\"{exe}\",0");
        }

        using (var command = prog.CreateSubKey(OpenCommand))
        {
            command.SetValue("", $"\"{exe}\" \"%1\"");
        }

        foreach (var d in documents)
        {
            using var ext = user.CreateSubKey(ClassesRoot + "." + d.Extension);
            using var shared = machine.OpenSubKey(ClassesRoot + "." + d.Extension);
            using (var withProgIds = ext.CreateSubKey("OpenWithProgids"))
            {
                withProgIds.SetValue(progId, "");
            }

            if (string.IsNullOrEmpty(ext.GetValue("") as string) && string.IsNullOrEmpty(shared?.GetValue("") as string))
            {
                ext.SetValue("", progId);
                if (string.IsNullOrEmpty(ext.GetValue("Content Type") as string) && string.IsNullOrEmpty(shared?.GetValue("Content Type") as string))
                {
                    var type = d.MimeType.ToLowerInvariant();
                    ext.SetValue("Content Type", type);
                    contentTypes.Add("." + d.Extension.ToLowerInvariant() + "=" + type);
                    prog.SetValue(ContentTypes, string.Join(';', contentTypes));
                }
            }
        }

    }

    [SupportedOSPlatform("windows")]
    internal static void RemoveDocumentTypes(RegistryKey user, string appId, string dir)
    {
        var progId = appId + ".document";
        string[] extensions;
        string? set;
        using (var prog = user.OpenSubKey(ClassesRoot + progId))
        {
            if (prog is null || !IsOurs(prog, appId, dir))
            {
                return;
            }

            // Absent on what 1.8.0 to 1.9.0 installed: they set the type whenever they took the default.
            set = prog.GetValue(ContentTypes) as string;

            extensions = ((prog.GetValue(ExtensionsMarker) as string) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        }

        foreach (var e in extensions)
        {
            bool empty;
            using (var ext = user.OpenSubKey(ClassesRoot + e, writable: true))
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

                var ours = string.Equals(ext.GetValue("") as string, progId, StringComparison.Ordinal);
                if (set is null ? ours : set.Split(';').Contains(e.ToLowerInvariant() + "=" + ext.GetValue("Content Type") as string, StringComparer.Ordinal))
                {
                    ext.DeleteValue("Content Type", throwOnMissingValue: false);
                }

                if (ours)
                {
                    ext.DeleteValue("", throwOnMissingValue: false);
                }

                // A key this install made and nothing else uses goes away with it; one that holds anything else (another program's choice) stays.
                empty = ext.ValueCount == 0 && ext.SubKeyCount == 0;
            }

            if (empty)
            {
                user.DeleteSubKey(ClassesRoot + e, throwOnMissingSubKey: false);
            }
        }
    }

    [SupportedOSPlatform("windows")]
    internal static void RemoveSchemes(RegistryKey user, string appId, string dir, List<string> removed)
    {
        using var classes = user.OpenSubKey(ClassesRoot.TrimEnd('\\'), writable: true);
        if (classes is null)
        {
            return;
        }

        foreach (var name in classes.GetSubKeyNames())
        {
            bool ours;
            using (var key = classes.OpenSubKey(name))
            {
                ours = key is not null && IsOurs(key, appId, dir);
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

    /// <summary>
    /// The script the Apps &amp; features Uninstall button runs: it removes the shortcut, the registry entry and the schemes and file types that are still
    /// the app's (the same rule as <c>oneapp uninstall</c>), then the folder once this script has exited. It finds all of them from the app id, so an
    /// update archive can carry it.
    /// </summary>
    internal static string UninstallScript(string appId) =>
        $$"""
        $ErrorActionPreference = 'SilentlyContinue'
        $id = '{{Quote(appId)}}'
        $progId = "$id.document"
        $dir = [IO.Path]::Combine([Environment]::GetFolderPath('LocalApplicationData'), 'Programs', $id)
        $entry = "HKCU:\{{UninstallRoot}}$id"
        $name = (Get-ItemProperty -LiteralPath $entry).DisplayName
        if ($name) {
            $name = ($name.Split([IO.Path]::GetInvalidFileNameChars()) -join '').Trim()
            if (-not $name) { $name = 'App' }
            Remove-Item -LiteralPath ([IO.Path]::Combine([Environment]::GetFolderPath('Programs'), "$name.lnk")) -Force
        }
        Remove-Item -LiteralPath $entry -Recurse -Force
        $classes = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Classes', $true)
        function Test-Ours($key) {
            if ($null -eq $key -or $key.GetValue('OneAppId') -cne $id) { return $false }
            $command = $key.OpenSubKey('shell\open\command')
            if ($null -eq $command) { return $true }
            if ($null -ne $command.GetValue('DelegateExecute')) { return $false }
            $line = $command.GetValue('')
            return $null -eq $line -or ([string]$line).StartsWith('"' + $dir + '\', [StringComparison]::OrdinalIgnoreCase)
        }
        $prog = $classes.OpenSubKey($progId)
        if (Test-Ours $prog) {
            $set = $prog.GetValue('OnePlatformContentTypes')
            foreach ($e in ([string]$prog.GetValue('OneAppExtensions')).Split([char[]]';', [StringSplitOptions]::RemoveEmptyEntries)) {
                $ext = $classes.OpenSubKey($e, $true)
                if ($null -eq $ext) { continue }
                $with = $ext.OpenSubKey('OpenWithProgids', $true)
                if ($with) { $with.DeleteValue($progId, $false) }
                $mine = $ext.GetValue('') -ceq $progId
                $type = $ext.GetValue('Content Type')
                if ($(if ($null -eq $set) { $mine } else { ([string]$set).Split(';') -ccontains "$($e.ToLowerInvariant())=$type" })) { $ext.DeleteValue('Content Type', $false) }
                if ($mine) { $ext.DeleteValue('', $false) }
                if ($with -and $with.ValueCount -eq 0 -and $with.SubKeyCount -eq 0) { $ext.DeleteSubKey('OpenWithProgids', $false) }
                if ($ext.ValueCount -eq 0 -and $ext.SubKeyCount -eq 0) { $classes.DeleteSubKey($e, $false) }
            }
        }
        foreach ($n in $classes.GetSubKeyNames()) {
            if (Test-Ours ($classes.OpenSubKey($n))) { $classes.DeleteSubKeyTree($n, $false) }
        }
        # The folder holds this script, so it is removed by a process that starts after this one has ended.
        Start-Process -WindowStyle Hidden -FilePath cmd.exe -ArgumentList "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q `"$dir`""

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
