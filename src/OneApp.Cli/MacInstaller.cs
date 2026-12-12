using System.Globalization;
using System.Security;
using System.Text;

namespace OneApp.Cli;

/// <summary>
/// Installs an app on macOS as an application bundle, the form LaunchServices, the Dock and Finder understand: <c>Name.app/Contents</c> with
/// <c>Info.plist</c>, <c>Resources/AppIcon.icns</c> and the published program in <c>MacOS</c>. The bundle goes in <c>--prefix</c> (default
/// <c>~/Applications</c>), never in the system's folder. With <c>--dmg</c> a disk image holding the bundle and a link to Applications is built
/// with the system's <c>hdiutil</c>. The bundle is sealed with an ad-hoc signature (no identity), which Apple silicon requires and which ties the
/// bundle identifier to the program, and the result is checked with <c>codesign --verify --deep --strict</c>. <c>--identity NAME</c> (or
/// <c>ONEAPP_SIGN_IDENTITY</c>) signs with a certificate instead, with the hardened runtime and a timestamp; notarizing the result is done by
/// whoever owns the account (<c>docs/packaging.md</c>).
/// </summary>
/// <remarks>
/// The app says what to write through the same MSBuild properties as on Linux: <c>OneAppId</c> (the bundle identifier), <c>OneAppName</c>,
/// <c>OneAppIcon</c> (a PNG, ideally 1024 pixels square; it is scaled to every size an icon set needs), and <c>OneAppVersion</c> (default 1.0).
/// </remarks>
internal static class MacInstaller
{
    public static async Task<int> InstallAsync(CliArgs args)
    {
        var project = Installer.FindProject(args.Word(1, "project file or folder"));
        var projectDir = Path.GetDirectoryName(project)!;
        var p = await Installer.ReadProperties(project, SigningConfig.ProjectProperties).ConfigureAwait(false);
        var signing = SigningConfig.ForCommand(args, p, projectDir).Mac();
        var appId = Installer.RequireAppId(p, project);
        var name = BundleName(p.GetValueOrDefault("OneAppName") is { Length: > 0 } n ? n : appId[(appId.LastIndexOf('.') + 1)..]);
        var exeName = p.GetValueOrDefault("AssemblyName") is { Length: > 0 } an ? an : Path.GetFileNameWithoutExtension(project);
        var version = p.GetValueOrDefault("OneAppVersion") is { Length: > 0 } v ? v : "1.0";
        var configuration = args.Option("configuration") ?? "Release";
        var rid = args.Option("rid") ?? "osx-" + (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64");
        var prefix = Path.GetFullPath(args.Option("prefix") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications"));
        var bundle = Path.Combine(prefix, name + ".app");
        var work = Path.Combine(Path.GetTempPath(), "oneapp-" + Guid.NewGuid().ToString("N"));
        var stage = Path.Combine(work, "publish");
        var building = Path.Combine(work, name + ".app");

        try
        {
            // NativeAOT when the project asks for it; --no-aot publishes the same app as a self-contained managed build instead.
            var publish = new List<string> { "publish", project, "-c", configuration, "-r", rid, "-o", stage, "--nologo", "-v", "quiet", "-clp:NoSummary", "-p:NativeDebugSymbols=false" };
            if (args.Flag("no-aot"))
            {
                publish.AddRange(["-p:PublishAot=false", "--self-contained"]);
            }

            var code = await Installer.RunAsync(DotnetHost.Path(), publish).ConfigureAwait(false);
            if (code != 0)
            {
                throw new CliException("publish_failed", $"dotnet publish failed with exit code {code}." + Installer.TempSpaceHint(), 1);
            }

            if (!File.Exists(Path.Combine(stage, exeName)))
            {
                throw new CliException("publish_failed", $"The publish folder has no '{exeName}' program.", 1);
            }

            // Debug symbols and documentation files from the publish folder do not belong in a program people run.
            foreach (var junk in Directory.EnumerateFileSystemEntries(stage).Where(e => e.EndsWith(".pdb", StringComparison.Ordinal) || e.EndsWith(".xml", StringComparison.Ordinal) || e.EndsWith(".dSYM", StringComparison.Ordinal)).ToArray())
            {
                if (Directory.Exists(junk))
                {
                    Directory.Delete(junk, recursive: true);
                }
                else
                {
                    File.Delete(junk);
                }
            }

            var macos = Path.Combine(building, "Contents", "MacOS");
            var resources = Path.Combine(building, "Contents", "Resources");
            Directory.CreateDirectory(Path.GetDirectoryName(macos)!);
            Directory.Move(stage, macos);
            Directory.CreateDirectory(resources);
            Installer.MakeExecutable(Path.Combine(macos, exeName));

            var hasIcon = false;
            if (p.GetValueOrDefault("OneAppIcon") is { Length: > 0 } icon)
            {
                var source = Path.GetFullPath(Path.Combine(projectDir, icon));
                await MakeIcns(source, Path.Combine(resources, "AppIcon.icns"), work).ConfigureAwait(false);
                hasIcon = true;
            }

            File.WriteAllText(Path.Combine(building, "Contents", "Info.plist"), InfoPlist(appId, name, exeName, version, hasIcon, Declarations.Schemes(p), Declarations.Usage(p), Declarations.DocumentTypes(p)), new UTF8Encoding(false));

            Directory.CreateDirectory(prefix);
            if (Directory.Exists(bundle))
            {
                Directory.Delete(bundle, recursive: true);
            }

            Directory.Move(building, bundle);

            // Ad hoc unless an identity is configured (--identity, ONEAPP_SIGN_IDENTITY, <OneAppSignIdentity> or the per-user signing file): ad hoc
            // binds Info.plist to the program so the system knows the app by its bundle identifier (notifications and permissions are kept per
            // identifier), and Apple silicon refuses unsigned code. A Developer ID identity replaces it and adds the hardened runtime; a managed
            // build then also needs the runtime's entitlements.
            var identity = signing.Identity;
            var entitlements = args.Option("entitlements");
            if (entitlements is null && identity != MacSigning.AdHoc && args.Flag("no-aot"))
            {
                entitlements = Path.Combine(work, "managed.entitlements");
                File.WriteAllText(entitlements, MacSigning.ManagedEntitlements, new UTF8Encoding(false));
            }

            await MacSigning.SealAsync(bundle, Path.Combine(bundle, "Contents", "MacOS", exeName), identity, entitlements).ConfigureAwait(false);

            var notarized = "no: ad-hoc signed; set a Developer ID identity to notarize";
            if (signing.Notary is { } notary)
            {
                // The app is notarized and stapled first, then put in the image, which is notarized and stapled in turn. A ticket on the app itself
                // is what lets it open with no network after the user drags it out of the image; the image's ticket alone is looked up online.
                var zip = Path.Combine(work, name + ".zip");
                var zipped = await Installer.RunAsync("/usr/bin/ditto", ["-c", "-k", "--keepParent", bundle, zip]).ConfigureAwait(false);
                if (zipped != 0)
                {
                    throw new CliException("notarize_failed", $"Zipping the bundle for the notary service failed with exit code {zipped}.", 1);
                }

                await Notarization.RunAsync(zip, [bundle], notary).ConfigureAwait(false);
                notarized = "yes: accepted by Apple and stapled";
            }
            else if (identity != MacSigning.AdHoc)
            {
                notarized = "no: no notary settings; set ONEAPP_NOTARY_KEY, ONEAPP_NOTARY_KEY_ID and ONEAPP_NOTARY_ISSUER (see docs/packaging.md)";
            }

            string? dmg = null;
            if (args.Flag("dmg") || args.Option("dmg-out") is not null)
            {
                dmg = Path.GetFullPath(args.Option("dmg-out") ?? Path.Combine(prefix, name + ".dmg"));
                await MakeDmg(bundle, name, dmg, work).ConfigureAwait(false);
                if (identity != MacSigning.AdHoc)
                {
                    await MacSigning.SignImageAsync(dmg, identity).ConfigureAwait(false);
                }

                if (signing.Notary is { } imageNotary)
                {
                    await Notarization.RunAsync(dmg, [dmg], imageNotary).ConfigureAwait(false);
                }
            }

            if (!notarized.StartsWith("yes", StringComparison.Ordinal))
            {
                Console.Error.WriteLine("oneapp: not notarized (" + notarized[4..] + "). People who download this app will see Gatekeeper's warning.");
            }

            Console.Out.WriteLine(Installer.Json(("appId", appId), ("bundle", bundle), ("exec", Path.Combine(bundle, "Contents", "MacOS", exeName)), ("dmg", dmg), ("signed", identity == MacSigning.AdHoc ? "ad-hoc" : identity), ("notarized", notarized)));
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
        var prefix = Path.GetFullPath(args.Option("prefix") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications"));
        var removed = new List<string>();
        if (Directory.Exists(prefix))
        {
            foreach (var bundle in Directory.GetDirectories(prefix, "*.app"))
            {
                var plist = Path.Combine(bundle, "Contents", "Info.plist");
                if (File.Exists(plist) && File.ReadAllText(plist).Contains("<key>CFBundleIdentifier</key>\n\t<string>" + Escape(appId) + "</string>", StringComparison.Ordinal))
                {
                    Directory.Delete(bundle, recursive: true);
                    removed.Add(bundle);
                }
            }
        }

        Console.Out.WriteLine(Installer.Json(("appId", appId), ("removed", string.Join('\n', removed))));
        return removed.Count > 0 ? 0 : 1;
    }

    // The bundle's folder name is shown in Finder, so it keeps the app's display name; only what a path cannot hold is removed.
    private static string BundleName(string name)
    {
        var clean = new string([.. name.Where(c => c is not ('/' or ':' or '\\' or '\0'))]).Trim();
        return clean.Length > 0 ? clean : "App";
    }

    private static string Escape(string s) => SecurityElement.Escape(s) ?? "";

    internal static string InfoPlist(string appId, string name, string exeName, string version, bool hasIcon, IReadOnlyList<string>? schemes = null, IReadOnlyDictionary<string, string>? usage = null, IReadOnlyList<Declarations.DocType>? documents = null)
    {
        var sb = new StringBuilder();
        sb.Append("""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>

            """);
        void Entry(string key, string value) => sb.Append("\t<key>").Append(key).Append("</key>\n\t<string>").Append(Escape(value)).Append("</string>\n");
        Entry("CFBundleIdentifier", appId);
        Entry("CFBundleName", name);
        Entry("CFBundleDisplayName", name);
        Entry("CFBundleExecutable", exeName);
        Entry("CFBundlePackageType", "APPL");
        Entry("CFBundleInfoDictionaryVersion", "6.0");
        Entry("CFBundleShortVersionString", version);
        Entry("CFBundleVersion", version);
        Entry("LSMinimumSystemVersion", "13.0");
        Entry("NSPrincipalClass", "NSApplication");
        if (hasIcon)
        {
            Entry("CFBundleIconFile", "AppIcon");
        }

        sb.Append("\t<key>NSHighResolutionCapable</key>\n\t<true/>\n");
        sb.Append(Declarations.PlistUrlTypes(appId, schemes ?? [], "\t"));
        sb.Append(Declarations.PlistDocumentTypes(documents ?? [], "\t", inPlace: false));
        sb.Append(Declarations.PlistUsageEntries(usage ?? new Dictionary<string, string>(), "\t"));
        sb.Append("</dict>\n</plist>\n");
        return sb.ToString();
    }

    // The sizes an icon set holds, as the system's iconutil expects them named.
    private static readonly (int Pixels, string File)[] IconSizes =
    [
        (16, "icon_16x16"), (32, "icon_16x16@2x"), (32, "icon_32x32"), (64, "icon_32x32@2x"), (128, "icon_128x128"), (256, "icon_128x128@2x"),
        (256, "icon_256x256"), (512, "icon_256x256@2x"), (512, "icon_512x512"), (1024, "icon_512x512@2x"),
    ];

    private static async Task MakeIcns(string source, string target, string work)
    {
        if (!File.Exists(source))
        {
            throw new CliException("icon_missing", $"OneAppIcon points at '{source}', which does not exist.", 2);
        }

        if (Installer.PngSize(File.ReadAllBytes(source)) is null)
        {
            throw new CliException("icon_invalid", $"'{source}' is not a PNG image; macOS bundles take a PNG (ideally 1024 pixels square).", 2);
        }

        var set = Path.Combine(work, "AppIcon.iconset");
        Directory.CreateDirectory(set);
        foreach (var (pixels, file) in IconSizes)
        {
            var px = pixels.ToString(CultureInfo.InvariantCulture);
            var code = await Installer.RunAsync("/usr/bin/sips", ["-z", px, px, source, "--out", Path.Combine(set, file + ".png")]).ConfigureAwait(false);
            if (code != 0)
            {
                throw new CliException("icon_failed", $"sips could not scale the icon (exit code {code}).", 1);
            }
        }

        var made = await Installer.RunAsync("/usr/bin/iconutil", ["-c", "icns", "-o", target, set]).ConfigureAwait(false);
        if (made != 0)
        {
            throw new CliException("icon_failed", $"iconutil could not build the icon set (exit code {made}).", 1);
        }
    }

    // A read-only compressed image holding the app and a link to /Applications, so opening it shows the usual drag-to-install window.
    private static async Task MakeDmg(string bundle, string volume, string dmg, string work)
    {
        var folder = Path.Combine(work, "dmg");
        Directory.CreateDirectory(folder);
        // ditto keeps extended attributes (where a signature on a plain file lives) and symbolic links, which cp -R does not promise to.
        var copy = await Installer.RunAsync("/usr/bin/ditto", [bundle, Path.Combine(folder, Path.GetFileName(bundle))]).ConfigureAwait(false);
        if (copy != 0)
        {
            throw new CliException("dmg_failed", $"Copying the bundle failed with exit code {copy}.", 1);
        }

        File.CreateSymbolicLink(Path.Combine(folder, "Applications"), "/Applications");
        Directory.CreateDirectory(Path.GetDirectoryName(dmg)!);
        // hdiutil sometimes answers "Resource busy" while the system is still releasing the previous image's volume; a short wait fixes it.
        var code = 1;
        for (var attempt = 0; attempt < 4 && code != 0; attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            }

            code = await Installer.RunAsync("/usr/bin/hdiutil", ["create", "-volname", volume, "-srcfolder", folder, "-ov", "-format", "UDZO", dmg]).ConfigureAwait(false);
        }

        if (code != 0)
        {
            throw new CliException("dmg_failed", $"hdiutil failed with exit code {code}.", 1);
        }
    }
}
