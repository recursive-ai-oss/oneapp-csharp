using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace OneApp.Update;

/// <summary>How one kind of installation is replaced by a newer one. Internal: tests substitute fakes for the process launch.</summary>
internal interface IUpdateApplier
{
    InstallKind Kind { get; }

    /// <summary>The manifest <c>target</c> this installation takes.</summary>
    string Target { get; }

    string Arch { get; }

    /// <summary>Non-null when something else updates this installation.</summary>
    string? ManagedBy { get; }

    /// <summary>Installs <paramref name="file"/> (already verified) and arranges the restart; calls <paramref name="exit"/> last. Throws and leaves the old version when it cannot.</summary>
    Task ApplyAsync(string file, string version, Action exit, CancellationToken cancellationToken);
}

/// <summary>Picks the applier for the running process.</summary>
internal static class UpdateAppliers
{
    internal static string CurrentArch => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    internal static IUpdateApplier ForThisProcess()
    {
        if (OnePlatform.RunningOn.Phone)
        {
            return new ManagedApplier(OnePlatform.RunningOn.Android ? "the app store (Google Play or your own channel)" : "the App Store or your own distribution channel");
        }

        var exe = Environment.ProcessPath ?? "";
        if (OperatingSystem.IsLinux())
        {
            return Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image && File.Exists(image)
                ? new AppImageApplier(image, UpdateProcesses.RelaunchAfterExit)
                : new ManagedApplier(exe.StartsWith("/usr/", StringComparison.Ordinal) ? "the system's package manager (apt, with the newer .deb)" : "whatever installed it: this copy was not started from an AppImage");
        }

        if (OperatingSystem.IsWindows())
        {
            if (exe.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase))
            {
                return new MsixApplier(exe, UpdateProcesses.StartDetached);
            }

            return new WindowsFolderApplier(Path.GetDirectoryName(exe) ?? "", Path.GetFileName(exe), AppContext.GetData("OneApp.Update.AppId") as string ?? "", UpdateProcesses.StartDetached);
        }

        if (OperatingSystem.IsMacOS())
        {
            var bundle = MacApplier.BundleOf(exe);
            return bundle is null
                ? new ManagedApplier("whatever installed it: this copy is not inside an .app bundle")
                : new MacApplier(bundle, UpdateProcesses.RelaunchAfterExit, UpdateProcesses.Capture);
        }

        return new ManagedApplier("the host that runs it");
    }
}

internal static class UpdateProcesses
{
    /// <summary>Waits for this process to end, then runs <paramref name="script"/> (a shell snippet given the later arguments as $1, $2 ...), from a shell that outlives it. The old process's AppImage variables are left out so the new one starts clean.</summary>
    internal static void RelaunchAfterExit(string script, string[] args)
    {
        var psi = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        psi.ArgumentList.Add("-c");
        // $0 is the pid to wait for; the rest of the arguments are what the script is given.
        psi.ArgumentList.Add("while kill -0 \"$0\" 2>/dev/null; do sleep 0.2; done; " + script);
        psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        foreach (var v in new[] { "APPDIR", "APPIMAGE", "ARGV0", "OWD" })
        {
            psi.Environment.Remove(v);
        }

        psi.RedirectStandardInput = false;
        Process.Start(psi)?.Dispose();
    }

    internal static void StartDetached(string file, string[] args)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        Process.Start(psi)?.Dispose();
    }

    /// <summary>Runs a system tool and returns its combined output; null when it cannot run.</summary>
    internal static string? Capture(string file, string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args)
            {
                psi.ArgumentList.Add(a);
            }

            using var p = Process.Start(psi);
            if (p is null)
            {
                return null;
            }

            var err = p.StandardError.ReadToEndAsync();
            var o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(30_000);
            return o + err.GetAwaiter().GetResult() + "\nexit=" + p.ExitCode.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}

internal sealed class ManagedApplier(string by) : IUpdateApplier
{
    public InstallKind Kind => InstallKind.Managed;

    public string Target => "managed";

    public string Arch => UpdateAppliers.CurrentArch;

    public string? ManagedBy => by;

    public Task ApplyAsync(string file, string version, Action exit, CancellationToken cancellationToken) =>
        throw new UpdateException(UpdateError.ManagedElsewhere, $"Updates for this installation are managed by {by}.");
}

/// <summary>An AppImage is one file: the new one is written beside it and renamed over it, so the old file is whole until the rename and the menu entry keeps pointing at it.</summary>
internal sealed class AppImageApplier(string imagePath, Action<string, string[]> relaunch) : IUpdateApplier
{
    public InstallKind Kind => InstallKind.AppImage;

    public string Target => "appimage";

    public string Arch => UpdateAppliers.CurrentArch;

    public string? ManagedBy => null;

    public Task ApplyAsync(string file, string version, Action exit, CancellationToken cancellationToken)
    {
        var temp = imagePath + ".update-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        try
        {
            File.Copy(file, temp, overwrite: true);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temp, (File.Exists(imagePath) ? File.GetUnixFileMode(imagePath) : (UnixFileMode)0b111_101_101) | UnixFileMode.UserExecute);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temp, imagePath, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        relaunch("exec \"$1\"", [imagePath]);
        exit();
        return Task.CompletedTask;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Left for the next apply to overwrite.
        }
    }
}

/// <summary>
/// Unpacks a zip into a folder, refusing entries that would land outside it, and restores the unix permission bits and symbolic links the archive carries.
/// Archives made by macOS's own tools carry extended attributes as AppleDouble entries (<c>__MACOSX/</c> and <c>._name</c> files). They are metadata for the
/// tool that extracts them, never files of the bundle, so they are skipped here; a macOS bundle is extracted with the system's <c>ditto</c> instead
/// (<see cref="ExtractBundle"/>), which restores them, and the code signatures of a bundle's non-Mach-O files live in them.
/// </summary>
internal static class UpdateZip
{
    /// <summary>Unpacks an app bundle's archive. On macOS the system's <c>ditto</c> does it, so extended attributes (a bundle's signatures) come back as the platform restores them; elsewhere, and in tests, <see cref="Extract"/>.</summary>
    internal static void ExtractBundle(string zip, string destination)
    {
        if (!OperatingSystem.IsMacOS() || !File.Exists("/usr/bin/ditto"))
        {
            Extract(zip, destination);
            return;
        }

        // ditto would trust the archive's paths, so they are checked first, exactly as for Extract.
        CheckEntries(zip, destination);
        Directory.CreateDirectory(destination);
        var psi = new ProcessStartInfo("/usr/bin/ditto") { UseShellExecute = false, RedirectStandardError = true };
        psi.ArgumentList.Add("-x");
        psi.ArgumentList.Add("-k");
        psi.ArgumentList.Add(zip);
        psi.ArgumentList.Add(destination);
        using var p = Process.Start(psi) ?? throw new UpdateException(UpdateError.InstallRefused, "ditto could not be started; nothing was changed.");
        var err = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(600_000))
        {
            p.Kill(entireProcessTree: true);
            throw new UpdateException(UpdateError.InstallRefused, "Unpacking the update took too long; nothing was changed.");
        }

        if (p.ExitCode != 0)
        {
            throw new UpdateException(UpdateError.InstallRefused, "Unpacking the update failed (" + err.GetAwaiter().GetResult().Trim() + "); nothing was changed.");
        }
    }

    private static void CheckEntries(string zip, string destination)
    {
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(zip);
        foreach (var entry in archive.Entries)
        {
            if (!Path.GetFullPath(Path.Combine(destination, entry.FullName)).StartsWith(root, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"The archive entry '{entry.FullName}' points outside the folder.");
            }
        }
    }

    internal static void Extract(string zip, string destination)
    {
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(destination);
        using var archive = ZipFile.OpenRead(zip);
        foreach (var entry in archive.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(destination, entry.FullName));
            if (!target.StartsWith(root, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"The archive entry '{entry.FullName}' points outside the folder.");
            }

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                if (!IsMacMetadataFolder(entry.FullName))
                {
                    Directory.CreateDirectory(target);
                }

                continue;
            }

            if (IsMacMetadataFolder(entry.FullName) || IsAppleDouble(entry))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!OperatingSystem.IsWindows() && ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 && entry.Length <= 4096)
            {
                // A symbolic link is stored as a file holding its target; frameworks inside a bundle rely on them.
                using var reader = new StreamReader(entry.Open());
                var linkTarget = reader.ReadToEnd();
                File.Delete(target);
                File.CreateSymbolicLink(target, linkTarget);
                continue;
            }

            entry.ExtractToFile(target, overwrite: true);
            if (!OperatingSystem.IsWindows() && (entry.ExternalAttributes >> 16) is var mode and not 0)
            {
                File.SetUnixFileMode(target, (UnixFileMode)(mode & 0x1FF));
            }
        }
    }

    private static bool IsMacMetadataFolder(string name) => name.StartsWith("__MACOSX/", StringComparison.Ordinal);

    /// <summary>A <c>._name</c> file that holds an AppleDouble header (magic 0x00051607). A real file that happens to start with <c>._</c> is kept.</summary>
    private static bool IsAppleDouble(ZipArchiveEntry entry)
    {
        if (!entry.Name.StartsWith("._", StringComparison.Ordinal) || entry.Length < 4)
        {
            return false;
        }

        Span<byte> head = stackalloc byte[4];
        using var s = entry.Open();
        return s.ReadAtLeast(head, 4, throwOnEndOfStream: false) == 4 && head[0] == 0x00 && head[1] == 0x05 && head[2] == 0x16 && head[3] == 0x07;
    }
}

/// <summary>
/// A per-user Windows install folder. The running program cannot be replaced under itself, so a copy of the current folder runs in a helper mode
/// (<see cref="UpdateHelper"/>) that waits for this process to end, swaps the folders, and starts the new program.
/// </summary>
internal sealed class WindowsFolderApplier(string installDir, string exeName, string appId, Action<string, string[]> start) : IUpdateApplier
{
    public InstallKind Kind => InstallKind.WindowsFolder;

    public string Target => "windows-folder";

    public string Arch => UpdateAppliers.CurrentArch;

    public string? ManagedBy => null;

    public Task ApplyAsync(string file, string version, Action exit, CancellationToken cancellationToken)
    {
        var dir = installDir.TrimEnd('\\', '/');
        var staging = dir + ".update";
        var helper = Path.Combine(Path.GetTempPath(), "oneapp-update-helper-" + Guid.NewGuid().ToString("N"));
        try
        {
            // The helper of an earlier update cannot remove its own folder while it runs; by now it has ended, so this one clears it.
            foreach (var old in Directory.EnumerateDirectories(Path.GetTempPath(), "oneapp-update-helper-*"))
            {
                TryDeleteTree(old);
            }

            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }

            UpdateZip.Extract(file, staging);
            if (!File.Exists(Path.Combine(staging, exeName)))
            {
                throw new UpdateException(UpdateError.InstallRefused, $"The update does not contain {exeName}; nothing was changed.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            UpdateHelper.CopyTree(dir, helper);
            start(Path.Combine(helper, exeName), [UpdateHelper.Flag, Environment.ProcessId.ToString(CultureInfo.InvariantCulture), dir, staging, dir + ".old", exeName, version, appId]);
        }
        catch
        {
            TryDeleteTree(staging);
            TryDeleteTree(helper);
            throw;
        }

        exit();
        return Task.CompletedTask;
    }

    private static void TryDeleteTree(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left behind; removed by the next attempt.
        }
    }
}

/// <summary>The part of the swap that runs after the app has exited, in a copy of the app's own program (no other binary is involved).</summary>
internal static class UpdateHelper
{
    /// <summary>The first argument that puts a program into helper mode.</summary>
    internal const string Flag = "--oneapp-apply-update";

    /// <summary>
    /// Runs the helper when <paramref name="args"/> ask for it. Called first thing by AppHost, so the app's own windows never open in that mode.
    /// </summary>
    /// <returns>True when this process was the helper (it has done its work and the caller should exit).</returns>
    internal static bool TryRun(string[] args)
    {
        // args are the process's command line, the program's own name first.
        return args.Length == 9 && args[1] == Flag && RunSwap(args[2..]);
    }

    /// <summary>Runs the helper and ends the process when this launch is one; otherwise does nothing.</summary>
    internal static void RunIfRequested()
    {
        if (TryRun(Environment.GetCommandLineArgs()))
        {
            Environment.Exit(0);
        }
    }

    private static bool RunSwap(string[] a)
    {
        _ = int.TryParse(a[0], NumberStyles.None, CultureInfo.InvariantCulture, out var pid);
        var swapped = Swap(pid, a[1], a[2], a[3], a[4], a[1] + Path.DirectorySeparatorChar + a[4], TimeSpan.FromSeconds(60), (exe, _) => UpdateProcesses.StartDetached(exe, []));
        if (swapped && OperatingSystem.IsWindows())
        {
            RecordVersion(a[6], a[5]);
        }

        return true;
    }

    /// <summary>Updates the version Apps and features lists for a per-user install, when the install wrote that entry.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void RecordVersion(string appId, string version)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + appId, writable: true);
            key?.SetValue("DisplayVersion", version);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            // The list shows the old number until the next install; the update itself is done.
        }
    }

    /// <summary>
    /// Waits for process <paramref name="pid"/> to end, renames <paramref name="install"/> to <paramref name="backup"/> and <paramref name="staging"/> to <paramref name="install"/>,
    /// carries the uninstaller and icon over, starts the new program, and removes the backup. When any step fails the old folder is put back and started instead.
    /// </summary>
    /// <returns>True when the new version is in place.</returns>
    internal static bool Swap(int pid, string install, string staging, string backup, string exeName, string exePath, TimeSpan wait, Action<string, string[]> start)
    {
        WaitForExit(pid, wait);
        var swapped = false;
        try
        {
            Retry(() =>
            {
                if (Directory.Exists(backup))
                {
                    Directory.Delete(backup, recursive: true);
                }

                Directory.Move(install, backup);
            });
            try
            {
                Directory.Move(staging, install);
                swapped = true;
            }
            catch
            {
                Directory.Move(backup, install);
                throw;
            }

            foreach (var extra in Directory.EnumerateFiles(backup).Where(f => f.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)))
            {
                var to = Path.Combine(install, Path.GetFileName(extra));
                if (!File.Exists(to))
                {
                    File.Copy(extra, to);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            swapped = false;
        }

        start(Path.Combine(install, exeName), []);
        try
        {
            // A scanner or an indexer can hold a file for a moment, so the backup is removed with retries.
            if (swapped && Directory.Exists(backup))
            {
                Retry(() => Directory.Delete(backup, recursive: true));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A leftover backup is harmless; the next update replaces it.
        }

        return swapped;
    }

    private static void Retry(Action action)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception e) when (i < 50 && e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }

    private static void WaitForExit(int pid, TimeSpan wait)
    {
        if (pid <= 0)
        {
            return;
        }

        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit(wait);
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
    }

    internal static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var d in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, d)));
        }

        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            File.Copy(f, Path.Combine(to, Path.GetRelativePath(from, f)), overwrite: true);
        }
    }
}

/// <summary>A Windows MSIX package: the system installs the newer package over the running one (which it closes), then the new one is started by its app id.</summary>
internal sealed class MsixApplier(string exePath, Action<string, string[]> start) : IUpdateApplier
{
    public InstallKind Kind => InstallKind.Msix;

    public string Target => "msix";

    public string Arch => UpdateAppliers.CurrentArch;

    public string? ManagedBy => null;

    /// <summary>The package family name, from the package's install folder <c>Name_version_arch__publisherId</c>; null when the path is not in that form.</summary>
    internal static string? FamilyName(string exe)
    {
        var marker = exe.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase);
        if (marker < 0)
        {
            return null;
        }

        var rest = exe[(marker + 13)..];
        var folder = rest[..Math.Max(0, rest.IndexOf('\\', StringComparison.Ordinal) is var i and >= 0 ? i : rest.Length)];
        var parts = folder.Split('_');
        var publisher = folder.Split("__") is { Length: 2 } two ? two[1] : null;
        return parts.Length >= 4 && publisher is { Length: > 0 } ? parts[0] + "_" + publisher : null;
    }

    public Task ApplyAsync(string file, string version, Action exit, CancellationToken cancellationToken)
    {
        var family = FamilyName(exePath) ?? throw new UpdateException(UpdateError.ApplyFailed, "The package's identity cannot be read from its install folder.");
        // The system closes this app while it installs; PowerShell then starts the new version, so it must outlive us.
        var script = $"Add-AppxPackage -Path '{file.Replace("'", "''", StringComparison.Ordinal)}' -ForceApplicationShutdown -ErrorAction Stop; Start-Process 'shell:AppsFolder\\{family}!App'";
        start("powershell.exe", ["-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-Command", script]);
        exit();
        return Task.CompletedTask;
    }
}

/// <summary>A macOS bundle: the new one must be signed by the same team as the running one when that one is signed, then replaces it by rename.</summary>
internal sealed class MacApplier(string bundle, Action<string, string[]> relaunch, Func<string, string[], string?> run) : IUpdateApplier
{
    public InstallKind Kind => InstallKind.MacApp;

    public string Target => "macos-app";

    public string Arch => UpdateAppliers.CurrentArch;

    public string? ManagedBy => null;

    internal static string? BundleOf(string exe)
    {
        var i = exe.IndexOf(".app/Contents/", StringComparison.Ordinal);
        return i < 0 ? null : exe[..(i + 4)];
    }

    /// <summary>The team in <c>codesign -dv</c> output, or null when the bundle is unsigned or ad hoc.</summary>
    internal static string? TeamOf(string? codesignOutput)
    {
        if (codesignOutput is null)
        {
            return null;
        }

        foreach (var line in codesignOutput.Split('\n'))
        {
            if (line.StartsWith("TeamIdentifier=", StringComparison.Ordinal))
            {
                var t = line["TeamIdentifier=".Length..].Trim();
                return t is "" or "not set" ? null : t;
            }
        }

        return null;
    }

    public Task ApplyAsync(string file, string version, Action exit, CancellationToken cancellationToken)
    {
        var parent = Path.GetDirectoryName(bundle)!;
        var staging = Path.Combine(parent, "." + Path.GetFileName(bundle) + ".update");
        var backup = Path.Combine(parent, "." + Path.GetFileName(bundle) + ".old");
        try
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }

            UpdateZip.ExtractBundle(file, staging);
            var fresh = Directory.EnumerateDirectories(staging, "*.app").FirstOrDefault()
                ?? throw new UpdateException(UpdateError.InstallRefused, "The update has no .app bundle; nothing was changed.");
            var current = TeamOf(run("/usr/bin/codesign", ["-dv", "--verbose=2", bundle]));
            if (current is not null)
            {
                var verify = run("/usr/bin/codesign", ["--verify", "--deep", "--strict", fresh]);
                if (verify is null || !verify.EndsWith("exit=0", StringComparison.Ordinal))
                {
                    throw new UpdateException(UpdateError.InstallRefused, "The new version's signature does not verify; nothing was changed.");
                }

                var next = TeamOf(run("/usr/bin/codesign", ["-dv", "--verbose=2", fresh]));
                if (next != current)
                {
                    throw new UpdateException(UpdateError.InstallRefused, $"The new version is signed by team '{next ?? "none"}', the running one by '{current}'; nothing was changed.");
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(backup))
            {
                Directory.Delete(backup, recursive: true);
            }

            Directory.Move(bundle, backup);
            try
            {
                Directory.Move(fresh, bundle);
            }
            catch
            {
                Directory.Move(backup, bundle);
                throw;
            }
        }
        catch
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }

            throw;
        }

        Directory.Delete(staging, recursive: true);
        // The old bundle is removed once the new one is open, so a failed start can still be recovered by hand.
        relaunch("/usr/bin/open -n \"$1\" && rm -rf \"$2\"", [bundle, backup]);
        exit();
        return Task.CompletedTask;
    }
}
