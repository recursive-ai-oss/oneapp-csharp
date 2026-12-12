using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace OneApp.Cli.Ios;

/// <summary>A built <c>.app</c> bundle for iOS.</summary>
/// <param name="App">The bundle folder.</param>
/// <param name="BundleId">Its bundle identifier (the app's id).</param>
/// <param name="Name">The name under the icon.</param>
/// <param name="Version">The bundle version.</param>
/// <param name="Signing"><c>ad-hoc</c> for the Simulator, otherwise <c>development</c> or <c>distribution</c> with the identity's SHA-1.</param>
/// <param name="Profile">The profile embedded for a device build; null for the Simulator.</param>
internal sealed record IosBundle(string App, string BundleId, string Name, string Version, string Signing, IosProfile? Profile);

/// <summary>Builds the <c>.app</c> bundle and <c>.ipa</c> of an app: the NativeAOT executable, <c>Info.plist</c>, icons, and the signature.</summary>
internal static class IosBundler
{
    /// <summary>The pixel sizes of the icon files iOS looks for: (points, scale, family).</summary>
    private static readonly (string Points, int Scale, bool Pad)[] IconFiles =
    [
        ("60x60", 2, false), ("60x60", 3, false), ("40x40", 2, false), ("40x40", 3, false), ("29x29", 2, false), ("29x29", 3, false),
        ("76x76", 2, true), ("83.5x83.5", 2, true), ("40x40", 2, true), ("29x29", 2, true),
    ];

    /// <summary>Publishes the app for iOS and assembles and signs the bundle in <paramref name="outDir"/>.</summary>
    /// <param name="project">The project file.</param>
    /// <param name="simulator">True for the Simulator (arm64, ad hoc signed), false for a device.</param>
    /// <param name="harness">True to include the development listener (and the local-network keys it needs).</param>
    /// <param name="outDir">The folder that receives <c>Name.app</c>.</param>
    /// <param name="args">The command line, for signing settings.</param>
    /// <param name="udid">The device the build is for, so the profile can be checked against it; null for the Simulator.</param>
    /// <param name="distribution">True to sign for ad hoc or store distribution instead of development.</param>
    public static async Task<IosBundle> BuildAsync(string project, bool simulator, bool harness, string outDir, CliArgs args, string? udid, bool distribution)
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw new CliException("ios_host", "Building for iOS links with Xcode's toolchain and the iOS SDK, so it needs a Mac with Xcode.", 1);
        }

        var sdkName = simulator ? "iphonesimulator" : "iphoneos";
        var (sdkExit, sdkOut, sdkErr) = await Tools.RunAsync("xcrun", ["--sdk", sdkName, "--show-sdk-version"]).ConfigureAwait(false);
        if (sdkExit != 0 || sdkOut.Trim().Length == 0)
        {
            throw new CliException("xcode_missing", $"xcrun could not find the {sdkName} SDK. Install Xcode, open it once to accept the licence, and run: xcode-select -s /Applications/Xcode.app/Contents/Developer. {sdkErr.Trim()}", 1);
        }

        var projectDir = Path.GetDirectoryName(project)!;
        var p = await Installer.ReadProperties(project, [.. SigningConfig.ProjectProperties, "IosBundleId", "IosOrientation", "IosMinimumVersion", Declarations.PushProperty]).ConfigureAwait(false);
        var push = Declarations.Push(p);
        var appId = p.GetValueOrDefault("IosBundleId") is { Length: > 0 } ib ? ib : Installer.RequireAppId(p, project);
        var name = p.GetValueOrDefault("OneAppName") is { Length: > 0 } n ? n : appId[(appId.LastIndexOf('.') + 1)..];
        var exe = p.GetValueOrDefault("AssemblyName") is { Length: > 0 } an ? an : Path.GetFileNameWithoutExtension(project);
        var version = p.GetValueOrDefault("OneAppVersion") is { Length: > 0 } v ? v : "1.0";
        var orientation = p.GetValueOrDefault("IosOrientation") is { Length: > 0 } o ? o : "all";
        if (orientation is not ("all" or "landscape" or "portrait"))
        {
            throw new CliException("bad_orientation", $"IosOrientation is all, landscape or portrait, got '{orientation}'.", 2);
        }

        var minimum = p.GetValueOrDefault("IosMinimumVersion") is { Length: > 0 } mv ? mv : "15.0";
        var signing = SigningConfig.ForCommand(args, p, projectDir).Ios();
        IosProfile? profile = null;
        if (!simulator)
        {
            profile = await IosProfile.FindAsync(appId, signing.ProfileFile, signing.ProfilesFolder, udid, development: !distribution).ConfigureAwait(false);
            if (push && profile?.ApsEnvironment is null)
            {
                throw new CliException("profile_without_push", $"OneAppPush is on, but the provisioning profile{(profile is null ? "" : " '" + profile.Name + "'")} has no Push Notifications capability. Enable Push Notifications for the App ID '{appId}' at developer.apple.com, regenerate the profile and build again.", 2);
            }
        }

        var rid = simulator ? "iossimulator-arm64" : "ios-arm64";
        var work = Path.Combine(Path.GetTempPath(), "oneapp-ios-" + Guid.NewGuid().ToString("N"));
        var stage = Path.Combine(work, "publish");
        Directory.CreateDirectory(stage);
        try
        {
            // The SDK lists iOS as a NativeAOT target only with the iOS workload, and a restore does not import the build files of packages, so the
            // compiler pack's identifiers are added from a file named on the command line, which restore does read.
            var packs = Path.Combine(work, "ios-aot.targets");
            // A simulator app is signed ad hoc, which carries no application identifier, and the Keychain refuses an app without one (-34018). The
            // simulator also refuses to launch an ad hoc signature that has entitlements, so they go into the executable itself, in the section
            // the system reads them from; the signature stays plain.
            var linkEntitlements = "";
            if (simulator)
            {
                var entitlementsFile = Path.Combine(work, "simulator-entitlements.plist");
                File.WriteAllText(entitlementsFile, SimulatorEntitlements(appId, push), new UTF8Encoding(false));
                linkEntitlements = "<LinkerArg Include=\"-Wl,-sectcreate,__TEXT,__entitlements," + SecurityElement.Escape(entitlementsFile) + "\" />";
            }

            File.WriteAllText(packs, "<Project><ItemGroup><KnownILCompilerPack Update=\"Microsoft.DotNet.ILCompiler\" ILCompilerRuntimeIdentifiers=\"%(ILCompilerRuntimeIdentifiers);ios-arm64;iossimulator-arm64\" />" + linkEntitlements + "</ItemGroup></Project>\n");
            var publish = new List<string>
            {
                "publish", project, "-p:CustomAfterMicrosoftCommonTargets=" + packs, "-c", "Release", "-r", rid, "-o", stage, "--nologo", "-v", "quiet", "-clp:NoSummary",
                $"-p:OneAppHarness={(harness ? "true" : "false")}", "-p:DebugType=none", "-p:DebugSymbols=false", "-p:NativeDebugSymbols=false",
                // The native build looks xcrun up on the PATH, which breaks when a PATH entry has a space in it; the full path always works.
                "-p:Xcrun=/usr/bin/xcrun",
            };
            // Extra MSBuild arguments for the publish, for building against a preview or a local package source.
            if (Environment.GetEnvironmentVariable("ONEAPP_PUBLISH_ARGS") is { Length: > 0 } extra)
            {
                publish.AddRange(SplitArguments(extra));
            }

            var code = await Installer.RunAsync(DotnetHost.Path(), publish).ConfigureAwait(false);
            if (code != 0)
            {
                throw new CliException("publish_failed", $"dotnet publish for {rid} failed with exit code {code}.", 1);
            }

            if (!File.Exists(Path.Combine(stage, exe)))
            {
                throw new CliException("publish_failed", $"The publish folder has no '{exe}' program. An iOS app needs a class Program with a static int Main(string[]) (see docs/mobile.md).", 1);
            }

            var bundle = Path.Combine(outDir, SafeFileName(name) + ".app");
            if (Directory.Exists(bundle))
            {
                Directory.Delete(bundle, recursive: true);
            }

            Directory.CreateDirectory(bundle);
            File.Copy(Path.Combine(stage, exe), Path.Combine(bundle, exe));
            Installer.MakeExecutable(Path.Combine(bundle, exe));
            foreach (var (assetName, assetFile) in AppAssetList.Read(stage))
            {
                // Files the project marked as assets sit beside the program in the bundle, which is the app's content root.
                var target = Path.Combine(bundle, assetName);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(assetFile, target, overwrite: true);
            }

            var hasIcon = false;
            var iconFiles = new List<string>();
            if (p.GetValueOrDefault("OneAppIcon") is { Length: > 0 } icon)
            {
                iconFiles = await MakeIconsAsync(Path.GetFullPath(Path.Combine(projectDir, icon)), bundle).ConfigureAwait(false);
                hasIcon = iconFiles.Count > 0;
            }

            File.WriteAllText(Path.Combine(bundle, "Info.plist"), InfoPlist(appId, name, exe, version, orientation, simulator, harness, sdkName, sdkOut.Trim(), minimum, hasIcon, Declarations.Schemes(p), Declarations.Usage(p), push, Declarations.DocumentTypes(p)), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(bundle, "PkgInfo"), "APPL????", new UTF8Encoding(false));

            string signedWith;
            if (simulator)
            {
                // The Simulator runs ad-hoc signed code: no account and no profile.
                await Tools.RunCheckedAsync("codesign_failed", "codesign", ["--force", "--sign", "-", "--timestamp=none", bundle]).ConfigureAwait(false);
                signedWith = "ad-hoc";
            }
            else
            {
                var identity = await ChooseIdentityAsync(signing.Identity, profile!).ConfigureAwait(false);
                File.Copy(profile!.File, Path.Combine(bundle, "embedded.mobileprovision"));
                var entitlements = Path.Combine(work, "entitlements.plist");
                File.WriteAllText(entitlements, profile.Entitlements(appId, push), new UTF8Encoding(false));
                await Tools.RunCheckedAsync("codesign_failed", "codesign", ["--force", "--sign", identity, "--entitlements", entitlements, "--timestamp=none", bundle]).ConfigureAwait(false);
                signedWith = (distribution ? "distribution " : "development ") + identity;
            }

            await Tools.RunCheckedAsync("codesign_verify_failed", "codesign", ["--verify", "--deep", "--strict", bundle]).ConfigureAwait(false);
            return new IosBundle(bundle, appId, name, BundleVersion(version), signedWith, profile);
        }
        finally
        {
            if (Directory.Exists(work))
            {
                Directory.Delete(work, recursive: true);
            }
        }
    }

    // The identity the profile lists: asked for by name or SHA-1, otherwise the first valid code-signing identity whose certificate is in the profile.
    private static async Task<string> ChooseIdentityAsync(string? asked, IosProfile profile)
    {
        var output = await Tools.RunCheckedAsync("identities_failed", "security", ["find-identity", "-v", "-p", "codesigning"]).ConfigureAwait(false);
        var found = new List<(string Sha1, string Name)>();
        foreach (var line in output.Split('\n'))
        {
            var open = line.IndexOf('"', StringComparison.Ordinal);
            var close = line.LastIndexOf('"');
            if (open > 0 && close > open && line.Contains(") ", StringComparison.Ordinal))
            {
                var sha = line[(line.IndexOf(") ", StringComparison.Ordinal) + 2)..open].Trim();
                found.Add((sha, line[(open + 1)..close]));
            }
        }

        if (asked is not null)
        {
            var match = found.FirstOrDefault(f => f.Sha1.Equals(asked, StringComparison.OrdinalIgnoreCase) || f.Name == asked);
            if (match.Sha1 is null)
            {
                throw new CliException("ios_identity_missing", $"No valid code-signing identity '{asked}' is in the keychains the shell can see (security find-identity -v -p codesigning).", 2);
            }

            if (!profile.CertificateSha1.Contains(match.Sha1))
            {
                throw new CliException("ios_identity_profile", $"The identity '{match.Name}' is not one of the certificates in the provisioning profile '{profile.Name}'.", 2);
            }

            return match.Sha1;
        }

        // The profile's certificates in the order the keychains list them; each is tried with a throwaway signature, because an identity whose
        // key asks for a password (a locked keychain, an access list without codesign) would otherwise leave the real signing waiting for ever.
        var candidates = found.Where(f => profile.CertificateSha1.Contains(f.Sha1)).ToList();
        if (candidates.Count == 0)
        {
            throw new CliException(
                "ios_identity_none",
                $"None of the code-signing identities in the keychains is a certificate listed by the provisioning profile '{profile.Name}'. Identities: " + (found.Count == 0 ? "none" : string.Join("; ", found.Select(f => f.Name))) + ". Add the profile's certificate (with its private key) to a keychain, or pass another profile with --ios-profile.",
                2);
        }

        var refused = new List<string>();
        foreach (var c in candidates)
        {
            if (await CanSignWithoutPromptAsync(c.Sha1).ConfigureAwait(false))
            {
                return c.Sha1;
            }

            refused.Add($"{c.Name} ({c.Sha1[..8]})");
        }

        var keychains = (await Tools.RunAsync("security", ["list-keychains"]).ConfigureAwait(false)).Output.Split('\n').Select(l => l.Trim().Trim('"')).Where(l => l.Length > 0);
        throw new CliException(
            "ios_identity_locked",
            "codesign could not use " + string.Join(", ", refused) + " within 10 seconds: its key needs a password or the keychain is locked. Keychains searched: " + string.Join(", ", keychains)
            + ". Unlock the one holding the identity (security unlock-keychain), allow codesign on its key (security set-key-partition-list), or name another identity with --ios-identity.",
            2);
    }

    private static async Task<bool> CanSignWithoutPromptAsync(string sha1)
    {
        var probe = Path.Combine(Path.GetTempPath(), "oneapp-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.Copy("/usr/bin/true", probe);
            var (code, _, _) = await Tools.RunAsync("codesign", ["--force", "--sign", sha1, "--timestamp=none", probe], timeout: TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            return code == 0;
        }
        finally
        {
            File.Delete(probe);
        }
    }

    /// <summary>The entitlements linked into a simulator app: its bundle id as application identifier and as its one keychain access group.</summary>
    internal static string SimulatorEntitlements(string bundleId, bool push = false)
    {
        var id = SecurityElement.Escape(bundleId);
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
            + "<plist version=\"1.0\">\n<dict>\n"
            + $"  <key>application-identifier</key><string>{id}</string>\n"
            + $"  <key>keychain-access-groups</key><array><string>{id}</string></array>\n"
            + (push ? "  <key>aps-environment</key><string>development</string>\n" : "")
            + "</dict>\n</plist>\n";
    }

    /// <summary>Writes an <c>.ipa</c> (a zip with <c>Payload/Name.app</c>) from a signed bundle.</summary>
    public static void WriteIpa(string bundle, string ipa)
    {
        if (File.Exists(ipa))
        {
            File.Delete(ipa);
        }

        using var zip = ZipFile.Open(ipa, ZipArchiveMode.Create);
        var root = "Payload/" + Path.GetFileName(bundle) + "/";
        foreach (var file in Directory.EnumerateFiles(bundle, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            var entry = zip.CreateEntry(root + Path.GetRelativePath(bundle, file).Replace('\\', '/'), CompressionLevel.Optimal);
            // The program and any framework binary must stay executable when the package is unpacked.
            var mode = OperatingSystem.IsWindows() ? (UnixFileMode)0x1ED : File.GetUnixFileMode(file);
            entry.ExternalAttributes = (0x8000 | (int)mode) << 16;
            using var from = File.OpenRead(file);
            using var to = entry.Open();
            from.CopyTo(to);
        }
    }


    /// <summary>Splits an argument line on spaces; a part in double quotes keeps its spaces, so a path such as "Application Support" stays one argument.</summary>
    internal static List<string> SplitArguments(string line)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        var any = false;
        foreach (var c in line)
        {
            if (c == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (c == ' ' && !quoted)
            {
                if (any || current.Length > 0)
                {
                    parts.Add(current.ToString());
                    current.Clear();
                    any = false;
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (any || current.Length > 0)
        {
            parts.Add(current.ToString());
        }

        return parts;
    }
    private static string SafeFileName(string name)
    {
        var sb = new StringBuilder();
        foreach (var c in name)
        {
            sb.Append(c is '/' or ':' or '\\' or '\0' ? '-' : c);
        }

        return sb.ToString().Trim();
    }

    /// <summary>A "1.2.3-beta" version becomes "1.2.3": a bundle version is up to three dot-separated integers.</summary>
    internal static string BundleVersion(string version)
    {
        var parts = new List<string>();
        foreach (var part in version.Split('-', '+')[0].Split('.'))
        {
            if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            {
                parts.Add(n.ToString(CultureInfo.InvariantCulture));
            }
        }

        return parts.Count == 0 ? "1.0.0" : string.Join('.', parts.Take(3));
    }

    // PNG icon files at the sizes iOS asks for, scaled with the system's own image tool; an SVG or other source is not converted here.
    private static async Task<List<string>> MakeIconsAsync(string source, string bundle)
    {
        var names = new List<string>();
        if (!source.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"warning: OneAppIcon '{source}' is not a PNG; the iOS bundle gets no icon. Use a square PNG of at least 1024 pixels.");
            return names;
        }

        foreach (var (points, scale, pad) in IconFiles)
        {
            var px = (int)Math.Round(double.Parse(points.Split('x')[0], CultureInfo.InvariantCulture) * scale);
            var file = $"AppIcon{points}{(pad ? "~ipad" : "")}@{scale}x.png";
            if (!names.Contains(file))
            {
                await Tools.RunCheckedAsync("icon_failed", "sips", ["-z", px.ToString(CultureInfo.InvariantCulture), px.ToString(CultureInfo.InvariantCulture), source, "--out", Path.Combine(bundle, file)]).ConfigureAwait(false);
                names.Add(file);
            }
        }

        return names;
    }

    /// <summary>The bundle's property list: identity, supported devices and orientations, the scene delegate OnePlatform registers, and for a development listener the local-network keys.</summary>
    internal static string InfoPlist(string bundleId, string name, string exe, string version, string orientation, bool simulator, bool harness, string sdkName, string sdkVersion, string minimum, bool hasIcon, IReadOnlyList<string>? schemes = null, IReadOnlyDictionary<string, string>? usage = null, bool push = false, IReadOnlyList<Declarations.DocType>? documents = null)
    {
        static string X(string s) => SecurityElement.Escape(s) ?? "";
        var v = BundleVersion(version);
        var phone = orientation switch
        {
            "landscape" => new[] { "UIInterfaceOrientationLandscapeLeft", "UIInterfaceOrientationLandscapeRight" },
            "portrait" => ["UIInterfaceOrientationPortrait"],
            _ => ["UIInterfaceOrientationPortrait", "UIInterfaceOrientationLandscapeLeft", "UIInterfaceOrientationLandscapeRight"],
        };
        var pad = orientation switch
        {
            "landscape" => phone,
            "portrait" => ["UIInterfaceOrientationPortrait", "UIInterfaceOrientationPortraitUpsideDown"],
            _ => [.. phone, "UIInterfaceOrientationPortraitUpsideDown"],
        };

        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        sb.Append("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n");
        sb.Append("<plist version=\"1.0\">\n<dict>\n");
        void Str(string key, string value) => sb.Append(CultureInfo.InvariantCulture, $"  <key>{key}</key><string>{X(value)}</string>\n");
        void Bool(string key, bool value) => sb.Append(CultureInfo.InvariantCulture, $"  <key>{key}</key><{(value ? "true" : "false")}/>\n");
        void Strings(string key, IEnumerable<string> values) => sb.Append(CultureInfo.InvariantCulture, $"  <key>{key}</key>\n  <array>{string.Concat(values.Select(s => $"<string>{X(s)}</string>"))}</array>\n");

        Str("CFBundleIdentifier", bundleId);
        Str("CFBundleExecutable", exe);
        Str("CFBundleName", name);
        Str("CFBundleDisplayName", name);
        Str("CFBundlePackageType", "APPL");
        Str("CFBundleInfoDictionaryVersion", "6.0");
        Str("CFBundleDevelopmentRegion", "en");
        Str("CFBundleVersion", v);
        Str("CFBundleShortVersionString", v);
        Str("MinimumOSVersion", minimum);
        Strings("CFBundleSupportedPlatforms", [simulator ? "iPhoneSimulator" : "iPhoneOS"]);
        Str("DTPlatformName", sdkName);
        Str("DTSDKName", sdkName + sdkVersion);
        Str("DTPlatformVersion", sdkVersion);
        sb.Append("  <key>UIDeviceFamily</key>\n  <array><integer>1</integer><integer>2</integer></array>\n");
        Strings("UIRequiredDeviceCapabilities", ["arm64", "metal"]);
        Strings("UISupportedInterfaceOrientations", phone);
        Strings("UISupportedInterfaceOrientations~ipad", pad);
        // Multitasking sizes on iPad (Split View, Slide Over) need every orientation and an app that may run in less than the full screen.
        Bool("UIRequiresFullScreen", orientation != "all");
        Bool("UIApplicationSupportsIndirectInputEvents", true);
        if (push)
        {
            // A message with content-available wakes the app for its data only when the app declares this mode.
            Strings("UIBackgroundModes", ["remote-notification"]);
        }
        // An empty launch screen tells iOS the app draws the whole screen; without the key it runs letter-boxed.
        sb.Append("  <key>UILaunchScreen</key>\n  <dict/>\n");
        if (hasIcon)
        {
            sb.Append("  <key>CFBundleIcons</key>\n  <dict><key>CFBundlePrimaryIcon</key><dict><key>CFBundleIconFiles</key><array><string>AppIcon60x60</string><string>AppIcon40x40</string><string>AppIcon29x29</string></array><key>CFBundleIconName</key><string>AppIcon</string></dict></dict>\n");
            sb.Append("  <key>CFBundleIcons~ipad</key>\n  <dict><key>CFBundlePrimaryIcon</key><dict><key>CFBundleIconFiles</key><array><string>AppIcon76x76</string><string>AppIcon83.5x83.5</string><string>AppIcon60x60</string><string>AppIcon40x40</string><string>AppIcon29x29</string></array><key>CFBundleIconName</key><string>AppIcon</string></dict></dict>\n");
        }

        // The scene lifecycle: the system creates a window scene and hands it to the delegate class the platform layer registers at start-up.
        sb.Append("  <key>UIApplicationSceneManifest</key>\n  <dict>\n");
        sb.Append("    <key>UIApplicationSupportsMultipleScenes</key><false/>\n");
        sb.Append("    <key>UISceneConfigurations</key>\n    <dict>\n      <key>UIWindowSceneSessionRoleApplication</key>\n      <array><dict>\n");
        sb.Append("        <key>UISceneConfigurationName</key><string>Default</string>\n");
        sb.Append("        <key>UISceneDelegateClassName</key><string>OnePlatformSceneDelegate</string>\n");
        sb.Append("      </dict></array>\n    </dict>\n  </dict>\n");
        if (harness)
        {
            Str("NSLocalNetworkUsageDescription", "Development builds accept connections from the oneapp tool on this network.");
            sb.Append("  <key>NSAppTransportSecurity</key>\n  <dict><key>NSAllowsLocalNetworking</key><true/></dict>\n");
        }

        sb.Append(Declarations.PlistUrlTypes(bundleId, schemes ?? [], "  "));
        sb.Append(Declarations.PlistDocumentTypes(documents ?? [], "  ", inPlace: true));
        sb.Append(Declarations.PlistUsageEntries(usage ?? new Dictionary<string, string>(), "  "));
        sb.Append("</dict>\n</plist>\n");
        return sb.ToString();
    }
}
