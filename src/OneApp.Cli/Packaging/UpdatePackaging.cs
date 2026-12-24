using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using OneApp.Update;

namespace OneApp.Cli.Packaging;

/// <summary>The publishing side of in-app updates: the signing key, the signed manifest, and the zip an installed folder or bundle is updated from.</summary>
internal static class UpdatePackaging
{
    internal const string ManifestName = "update.json";

    internal static string ArchOf(string rid) => rid.EndsWith("arm64", StringComparison.Ordinal) ? "arm64" : "x64";

    /// <summary><c>oneapp update-key</c>: makes the key pair once and keeps the private half with the other signing settings.</summary>
    internal static async Task<int> KeyAsync(CliArgs args)
    {
        var config = SigningConfig.DefaultConfigPath();
        var dir = Path.GetDirectoryName(config)!;
        var keyFile = Path.Combine(dir, "update-key.pk8");
        if (File.Exists(keyFile) && !args.Flag("force"))
        {
            var existing = File.ReadAllText(keyFile).Trim();
            Console.Out.WriteLine(Installer.Json(("keyFile", keyFile), ("publicKey", PublicOf(existing)), ("created", "false"), ("next", "Set <OneAppUpdateKey> in the project to publicKey. Use --force to replace the key (apps built with the old one stop accepting updates).")));
            return 0;
        }

        var (priv, pub) = UpdateManifest.CreateKey();
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(keyFile, priv + "\n").ConfigureAwait(false);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(keyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        // The signing file gets one line pointing at the key; the rest of what is in it stays as written.
        var json = new System.Text.Json.Nodes.JsonObject();
        if (File.Exists(config) && System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(config).ConfigureAwait(false), documentOptions: new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true }) is System.Text.Json.Nodes.JsonObject o)
        {
            json = o;
        }

        json["updateKey"] = "update-key.pk8";
        await File.WriteAllTextAsync(config, json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n").ConfigureAwait(false);
        Console.Out.WriteLine(Installer.Json(("keyFile", keyFile), ("publicKey", pub), ("created", "true"), ("next", "Set <OneAppUpdateKey>" + pub + "</OneAppUpdateKey> and <OneAppUpdateUrl> in the project; 'oneapp package --update-manifest' signs with the key.")));
        return 0;
    }

    private static string PublicOf(string privateKey)
    {
        using var k = ECDsa.Create();
        k.ImportPkcs8PrivateKey(Convert.FromBase64String(privateKey), out _);
        return Convert.ToBase64String(k.ExportSubjectPublicKeyInfo());
    }

    /// <summary>
    /// Adds a built file to <c>update.json</c> beside it, signed. A manifest already there for the same app and version keeps its other files (a second
    /// architecture or system); one for another version is replaced.
    /// </summary>
    internal static async Task AddAsync(CliArgs args, string project, string target, string arch, string file, string appId, string version)
    {
        var projectDir = Path.GetDirectoryName(project)!;
        var p = await Installer.ReadProperties(project, SigningConfig.ProjectProperties).ConfigureAwait(false);
        var key = SigningConfig.ForCommand(args, p, projectDir).UpdateKey()
            ?? throw new CliException("update_key_missing", "No update key is configured, so the manifest cannot be signed. Run 'oneapp update-key' once.", 2);
        var manifestPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, ManifestName);
        var files = new List<UpdateFile>();
        if (File.Exists(manifestPath))
        {
            try
            {
                var old = UpdateManifest.ReadUnverified(await File.ReadAllTextAsync(manifestPath).ConfigureAwait(false));
                if (old.App == appId && old.Version == version)
                {
                    files.AddRange(old.Files.Where(f => f.Target != target || f.Arch != arch));
                }
            }
            catch (UpdateException)
            {
                // A manifest that cannot be read is replaced.
            }
        }

        string hash;
        await using (var fs = File.OpenRead(file))
        {
            hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(fs).ConfigureAwait(false));
        }

        var name = Uri.EscapeDataString(Path.GetFileName(file));
        var baseUrl = args.Option("update-base");
        var url = baseUrl is null ? name : baseUrl.TrimEnd('/') + "/" + name;
        files.Add(new UpdateFile(target, arch, url, new FileInfo(file).Length, hash));
        var notes = args.Option("notes");
        if (notes is { Length: > 0 } && notes[0] == '@')
        {
            notes = await File.ReadAllTextAsync(notes[1..]).ConfigureAwait(false);
        }

        var min = args.Option("min-version") ?? p.GetValueOrDefault("OneAppUpdateMinVersion");
        var release = new UpdateRelease(appId, version, string.IsNullOrEmpty(min) ? null : min, DateTimeOffset.UtcNow, notes, files);
        await File.WriteAllTextAsync(manifestPath, UpdateManifest.Sign(release, key), new UTF8Encoding(false)).ConfigureAwait(false);
        Console.Error.WriteLine($"update manifest: {manifestPath} ({files.Count.ToString(CultureInfo.InvariantCulture)} file(s), version {version})");
    }

    /// <summary>
    /// <c>oneapp package &lt;project&gt; --format zip</c>: the archive a Windows per-user install folder or a macOS bundle is updated from. The program is published for
    /// <c>--rid</c> (default: this machine's win-* or osx-*); on macOS the bundle is built, signed and zipped with <c>ditto</c>.
    /// </summary>
    internal static async Task<int> ZipAsync(CliArgs args)
    {
        var project = Installer.FindProject(args.Word(1, "project file or folder"));
        var output = Packager.OutputFolder(args, project);
        var projectDir = Path.GetDirectoryName(project)!;
        var p = await Installer.ReadProperties(project, SigningConfig.ProjectProperties).ConfigureAwait(false);
        var appId = Installer.RequireAppId(p, project);
        var version = p.GetValueOrDefault("OneAppVersion") is { Length: > 0 } v ? v : "1.0.0";
        var name = p.GetValueOrDefault("AssemblyName") is { Length: > 0 } an ? an : Path.GetFileNameWithoutExtension(project);
        var rid = args.Option("rid") ?? (OperatingSystem.IsMacOS() ? "osx-" : "win-") + (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64");
        var target = rid.StartsWith("osx-", StringComparison.Ordinal) ? "macos-app" : rid.StartsWith("win-", StringComparison.Ordinal) ? "windows-folder" : throw new CliException("usage", $"--format zip is for win-* and osx-* runtime identifiers, not '{rid}'.", 2);
        var work = Path.Combine(Path.GetTempPath(), "oneapp-zip-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(output, $"{WindowsInstaller.FileName(name)}-{version}-{rid}.zip");
        try
        {
            Directory.CreateDirectory(output);
            if (File.Exists(file))
            {
                File.Delete(file);
            }

            if (target == "macos-app")
            {
                if (!OperatingSystem.IsMacOS())
                {
                    throw new CliException("unsupported", "A macOS update archive is built on macOS (the bundle is signed there).", 2);
                }

                var passthrough = new List<string> { "install", project, "--prefix", work, "--rid", rid };
                foreach (var o in new[] { "configuration", "identity", "entitlements" })
                {
                    if (args.Option(o) is { } val)
                    {
                        passthrough.AddRange(["--" + o, val]);
                    }
                }

                if (args.Flag("no-aot"))
                {
                    passthrough.Add("--no-aot");
                }

                var saved = Console.Out;
                int code;
                try
                {
                    Console.SetOut(TextWriter.Null);
                    code = await MacInstaller.InstallAsync(new CliArgs([.. passthrough])).ConfigureAwait(false);
                }
                finally
                {
                    Console.SetOut(saved);
                }

                var bundle = Directory.EnumerateDirectories(work, "*.app").FirstOrDefault() ?? throw new CliException("package_failed", "The bundle was not built.", 1);
                // ditto stores extended attributes as AppleDouble entries. They must stay: codesign keeps the signatures of the bundle's non-Mach-O files
                // (the managed assemblies) in them, and the updater extracts the archive with ditto too.
                var ditto = await Installer.RunAsync("/usr/bin/ditto", ["-c", "-k", "--keepParent", bundle, file]).ConfigureAwait(false);
                if (code != 0 || ditto != 0)
                {
                    throw new CliException("package_failed", "Building or zipping the bundle failed.", 1);
                }
            }
            else
            {
                var stage = Path.Combine(work, "publish");
                var publish = new List<string> { "publish", project, "-c", args.Option("configuration") ?? "Release", "-r", rid, "-o", stage, "--nologo", "-v", "quiet", "-clp:NoSummary", "-p:DebugType=None" };
                if (args.Flag("no-aot") || !OperatingSystem.IsWindows())
                {
                    publish.AddRange(["-p:PublishAot=false", "--self-contained"]);
                }

                if (await Installer.RunAsync(DotnetHost.Path(), publish).ConfigureAwait(false) != 0)
                {
                    throw new CliException("publish_failed", "dotnet publish failed.", 1);
                }

                if (!File.Exists(Path.Combine(stage, name + ".exe")))
                {
                    throw new CliException("publish_failed", $"The publish folder has no '{name}.exe' program.", 1);
                }

                // A per-user install keeps the uninstaller it was installed with unless the update brings one.
                File.WriteAllText(Path.Combine(stage, "uninstall.ps1"), WindowsInstaller.UninstallScript(appId), new UTF8Encoding(true));
                ZipFile.CreateFromDirectory(stage, file, CompressionLevel.Optimal, includeBaseDirectory: false);
            }

            if (args.Flag("update-manifest"))
            {
                await AddAsync(args, project, target, ArchOf(rid), file, appId, version).ConfigureAwait(false);
            }

            Console.Out.WriteLine(Installer.Json(("format", "zip"), ("file", file), ("size", new FileInfo(file).Length.ToString(CultureInfo.InvariantCulture)), ("package", appId), ("version", version), ("target", target)));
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
}
