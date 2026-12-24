using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Text.Json;

namespace OneApp.Cli.Android;

/// <summary>What <see cref="AndroidPackager.BuildAsync"/> made.</summary>
internal sealed record ApkResult(string File, string Package, string Library, string VersionName, int VersionCode, string[] Abis, bool Debuggable, string Signing, string CertificateSha256, long Size);

/// <summary>
/// Builds an Android package from a OneApp project: the app is published as a NativeAOT shared library for each ABI, wrapped with the manifest
/// and icon in an APK that the platform's NativeActivity subclass loads (its Java source is the platform package's), aligned, and signed. The tools are the SDK's aapt2
/// and zipalign and the NDK's linker; signing is managed code.
/// </summary>
internal static class AndroidPackager
{
    /// <summary>The ABIs a package carries by default, and the .NET runtime identifier of each.</summary>
    internal static readonly (string Abi, string Rid)[] Abis = [("arm64-v8a", "linux-bionic-arm64"), ("x86_64", "linux-bionic-x64")];

    /// <summary>
    /// The ABIs built when <c>--abi</c> is not given. An <c>.apk</c> is what people sideload onto a phone, and every current phone is arm64-v8a, so it carries that one
    /// (half the size); a store bundle carries every ABI because the store hands each device only its own.
    /// </summary>
    internal static string DefaultAbis(bool bundle) => bundle ? string.Join(',', Abis.Select(a => a.Abi)) : Abis[0].Abi;

    /// <summary>The oldest Android the package runs on (8.0).</summary>
    internal const int MinSdk = 26;

    /// <summary>The activity class the platform package ships (OnePlatform.MobileHosting.AndroidActivityClass), and the configuration changes it handles itself.</summary>
    internal const string ActivityClass = "dev.oneplatform.OnePlatformActivity";
    internal const string PushReceiverClass = "dev.oneplatform.OnePlatformPushReceiver";
    internal const string ShareProviderClass = "dev.oneplatform.OnePlatformShareProvider";

    private const string ConfigChanges = "orientation|screenSize|smallestScreenSize|screenLayout|density|keyboard|keyboardHidden|navigation|uiMode|fontScale|locale|layoutDirection|colorMode";

    /// <summary>
    /// The level the package is built for. Levels from 35 draw the window edge to edge and hand the app the insets; the host lays the page out inside them
    /// (<c>viewport-fit=auto</c>) at any level, so the default stays below 35 only for compatibility. <c>OneAppAndroidTargetSdk</c> raises it (Google Play asks for 35 or more).
    /// </summary>
    internal const int DefaultTargetSdk = 34;

    internal static readonly string[] ProjectProperties =
        ["OneAppAndroidTargetSdk", "OneAppAndroidPermissions", "OneAppAndroidOrientation", "OneAppAndroidIconBackground", "OneAppAndroidVersionCode", "OneAppAndroidMain", "OneAppMain", "OneAppAndroidInternet", "OneAppAndroidCleartext", Declarations.PushProperty, .. FirebaseValues.Properties, .. AndroidSigning.ProjectProperties];

    // The packs must be the version of the compiler that builds for the app's target framework. That is not the SDK's own version when
    // the SDK is newer than the framework (.NET 11 building net10.0): the SDK's table of compiler packs has the right one.
    internal const string RestoreTargets = """
        <Project>
          <PropertyGroup Condition="$(RuntimeIdentifier.StartsWith('linux-bionic'))"><PublishAot>true</PublishAot></PropertyGroup>
          <Target Name="OnePlatformRestoreBionic" BeforeTargets="CollectPackageDownloads" Condition="$(RuntimeIdentifier.StartsWith('linux-bionic'))">
            <ItemGroup>
              <_OneAppCompilerPack Include="@(KnownILCompilerPack)" Condition="'%(KnownILCompilerPack.TargetFramework)' == 'net$(_TargetFrameworkVersionWithoutV)'" />
            </ItemGroup>
            <PropertyGroup>
              <_OneAppCompilerVersion>@(_OneAppCompilerPack->'%(ILCompilerPackVersion)')</_OneAppCompilerVersion>
              <_OneAppCompilerVersion Condition="'$(_OneAppCompilerVersion)' == ''">$(BundledNETCoreAppPackageVersion)</_OneAppCompilerVersion>
            </PropertyGroup>
            <ItemGroup>
              <PackageDownload Condition="'$(_IsPublishing)' != 'true'" Include="runtime.$(NETCoreSdkPortableRuntimeIdentifier).Microsoft.DotNet.ILCompiler" Version="[$(_OneAppCompilerVersion)]" />
              <PackageDownload Include="Microsoft.NETCore.App.Runtime.NativeAOT.$(RuntimeIdentifier)" Version="[$(_OneAppCompilerVersion)]" />
            </ItemGroup>
          </Target>
        </Project>
        """;

    /// <summary>Builds the package. <paramref name="abis"/> limits the ABIs (an emulator or one device needs one).</summary>
    internal static async Task<ApkResult> BuildAsync(string project, Dictionary<string, string> p, string configuration, string[] abis, string output, AndroidSigningSettings signing, AndroidSdk sdk, Action<string> log, bool bundle = false)
    {
        var projectDir = Path.GetDirectoryName(project)!;
        var package = Installer.RequireAppId(p, project);
        if (package.Contains('-', StringComparison.Ordinal) || package.Split('.').Any(s => s.Length == 0))
        {
            throw new CliException("bad_package", $"'{package}' is not an Android package name: use letters, digits and '_' joined by dots (OneAppId org.example.notes becomes the package).", 2);
        }

        var assembly = p.GetValueOrDefault("AssemblyName") is { Length: > 0 } an ? an : Path.GetFileNameWithoutExtension(project);
        var library = new string([.. assembly.Where(c => char.IsAsciiLetterOrDigit(c) || c == '_')]);
        var label = p.GetValueOrDefault("OneAppName") is { Length: > 0 } n ? n : assembly;
        var versionName = p.GetValueOrDefault("OneAppVersion") is { Length: > 0 } v ? v : "1.0.0";
        var versionCode = VersionCode(p.GetValueOrDefault("OneAppAndroidVersionCode"), versionName);
        var targetSdk = TargetSdk(p.GetValueOrDefault("OneAppAndroidTargetSdk"));
        var debuggable = string.Equals(configuration, "Debug", StringComparison.OrdinalIgnoreCase);
        var work = Path.Combine(Path.GetFullPath(output), ".android-" + assembly);
        if (Directory.Exists(work))
        {
            Directory.Delete(work, true);
        }

        Directory.CreateDirectory(work);

        // The slow part (NativeAOT, once per ABI) comes after everything cheap that can fail.
        var icon = p.GetValueOrDefault("OneAppIcon") is { Length: > 0 } ip ? Path.GetFullPath(Path.Combine(projectDir, ip)) : null;
        if (icon is not null && !File.Exists(icon))
        {
            throw new CliException("icon_missing", $"OneAppIcon points at '{icon}', which does not exist.", 2);
        }

        var size = icon is null ? null : Installer.PngSize(File.ReadAllBytes(icon));
        if (icon is not null && size is null)
        {
            throw new CliException("icon_invalid", $"'{icon}' is not a PNG image; the Android icon needs a PNG (an SVG is not supported there).", 2);
        }

        if (size is { } sz && (sz.Width != sz.Height || sz.Width < 192))
        {
            log($"warning: the icon is {sz.Width}x{sz.Height}; a square PNG of 432 px or more is sharp on every screen.");
        }

        // The adapter's package shows in the project's items only once the project is restored, which the publish below does; restore now so the manifest knows.
        var firebase = Declarations.Firebase(p) || await UsesFirebaseAsync(project, projectDir).ConfigureAwait(false);
        var manifest = Path.Combine(work, "AndroidManifest.xml");
        var internet = debuggable || string.Equals(p.GetValueOrDefault("OneAppAndroidInternet"), "true", StringComparison.OrdinalIgnoreCase);
        var cleartext = AndroidCleartext.Parse(p.GetValueOrDefault("OneAppAndroidCleartext"));
        var permissions = (p.GetValueOrDefault("OneAppAndroidPermissions") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        await File.WriteAllTextAsync(manifest, Manifest(package, label, library, debuggable, internet, [.. permissions, .. Declarations.AndroidPermissions(Declarations.Usage(p))], p.GetValueOrDefault("OneAppAndroidOrientation") is { Length: > 0 } o ? o : "unspecified", icon is not null, Declarations.Schemes(p), Declarations.Push(p) || firebase, firebase, Declarations.DocumentTypes(p), cleartext)).ConfigureAwait(false);

        // The Firebase values go in as string resources, which Firebase reads at process start, before any app code: that is what lets a message start a stopped app.
        var firebaseValues = firebase ? FirebaseValues.Read(p, projectDir, package) : null;
        if (firebase && firebaseValues is null)
        {
            log("warning: the Firebase adapter is in the app but no Firebase values are set (OneAppFirebaseConfig, or OneAppFirebaseApplicationId/ApiKey/ProjectId). "
                + "A notification message cannot start a stopped app, and registering needs the values in PushConfiguration (otherwise PushFailure.NotConfigured).");
        }

        var res = Path.Combine(work, "res");
        string? resources = null;
        if (icon is not null || firebaseValues is not null || cleartext.Hosts.Count > 0)
        {
            if (icon is not null)
            {
                WriteIconResources(res, icon, p.GetValueOrDefault("OneAppAndroidIconBackground") is { Length: > 0 } bg ? bg : "#FFFFFF");
            }

            if (cleartext.Hosts.Count > 0)
            {
                Directory.CreateDirectory(Path.Combine(res, "xml"));
                await File.WriteAllTextAsync(Path.Combine(res, "xml", AndroidCleartext.ConfigName + ".xml"), cleartext.ConfigXml()).ConfigureAwait(false);
            }

            if (firebaseValues is not null)
            {
                Directory.CreateDirectory(Path.Combine(res, "values"));
                await File.WriteAllTextAsync(Path.Combine(res, "values", "oneapp-firebase.xml"), firebaseValues.ToResourceXml()).ConfigureAwait(false);
            }

            resources = Path.Combine(work, "resources.zip");
            await Tool(sdk.BuildTool("aapt2"), ["compile", "--dir", res, "-o", resources], work, "aapt2_failed").ConfigureAwait(false);
        }

        // Firebase Messaging, when the app references the adapter: the libraries' dex, resources and manifest entries, fetched and checked by the adapter's own build target.
        var fb = firebase ? await FirebaseAsync(project, package, manifest, work, configuration, sdk).ConfigureAwait(false) : null;
        if (fb is not null)
        {
            manifest = fb.Manifest;
        }

        var baseApk = Path.Combine(work, "base.apk");
        var link = new List<string> { "link", "-o", baseApk, "-I", sdk.AndroidJar!, "--manifest", manifest, "--min-sdk-version", MinSdk.ToString(CultureInfo.InvariantCulture),
            "--target-sdk-version", targetSdk.ToString(CultureInfo.InvariantCulture), "--version-code", versionCode.ToString(CultureInfo.InvariantCulture), "--version-name", versionName };
        if (bundle)
        {
            // A bundle's module keeps its manifest and resource table in the protocol-buffer form the store tools read.
            link.Add("--proto-format");
        }

        if (fb is not null)
        {
            // The libraries read their resources through R classes of their own packages; the link generates them, and they are compiled and dexed below.
            link.AddRange(["--non-final-ids", "--java", fb.RJava, "--extra-packages", fb.ResourcePackages]);
        }

        if (resources is not null)
        {
            link.Add(resources);
        }

        if (fb is not null)
        {
            link.AddRange(fb.Resources);
        }

        await Tool(sdk.BuildTool("aapt2"), link, work, "aapt2_failed").ConfigureAwait(false);
        var moreDex = fb is null ? [] : await fb.AllDexAsync(sdk, work).ConfigureAwait(false);

        var libraries = new List<(string Abi, string File)>();
        foreach (var abi in abis)
        {
            var rid = Array.Find(Abis, x => x.Abi == abi).Rid ?? throw new CliException("bad_abi", $"Unknown ABI '{abi}'. ABIs: {string.Join(", ", Abis.Select(x => x.Abi))}.", 2);
            var publish = Path.Combine(work, "publish", abi);
            log($"publishing {assembly} for {abi} (NativeAOT; the first build downloads the compiler and the runtime pack)");
            // Restore leaves out a package's own build files, so the packs an Android publish needs are named here; the platform package documents the same two items.
            var restoreTargets = Path.Combine(work, "android-restore.targets");
            File.WriteAllText(restoreTargets, RestoreTargets);
            var args = new List<string> { "publish", project, "-p:CustomAfterMicrosoftCommonTargets=" + restoreTargets, "-c", configuration, "-r", rid, "-o", publish, "-p:OneAppSiblingSources=" + (Environment.GetEnvironmentVariable("OneAppSiblingSources") ?? "false"), "-p:AndroidNdkPath=" + sdk.Ndk, "-p:DebugType=none", "-p:StripSymbols=true", "-nologo", "-v:q", "-clp:NoSummary" };
            await Tool(DotnetHost.Path(), args, projectDir, "publish_failed", new() { ["ANDROID_NDK"] = sdk.Ndk! }).ConfigureAwait(false);
            var built = Directory.GetFiles(publish, "*.so").FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(assembly, StringComparison.OrdinalIgnoreCase))
                ?? throw new CliException("publish_no_library", $"The publish for {abi} left no {assembly}.so in {publish}. Is the project an app with a Main method (OneAppMain names it)?", 1);
            libraries.Add((abi, built));
        }

        // Files the project marked as assets (OneAppAsset) were copied beside the library by the publish, and listed in oneapp-assets.txt.
        var assets = AppAssets(Path.Combine(work, "publish", abis[0]), log);
        var dex = await ActivityDexAsync(Path.Combine(work, "publish", abis[0], "activity"), work, sdk).ConfigureAwait(false);

        if (bundle)
        {
            var aab = Path.Combine(Path.GetFullPath(output), $"{assembly}-{versionName}-android.aab");
            Directory.CreateDirectory(Path.GetDirectoryName(aab)!);
            var bcert = signing.IsDebugKey ? ApkSigner.DebugKey(out _) : ApkSigner.LoadKeyStore(signing.KeyStore!, signing.Password);
            var bsha = BundleWriter.Write(baseApk, dex, libraries, library, aab, bcert, assets, moreDex);
            bcert.Dispose();
            DeleteWork(work);
            return new ApkResult(aab, package, library, versionName, versionCode, abis, debuggable, signing.IsDebugKey ? "debug key" : "release key", bsha, new FileInfo(aab).Length);
        }

        var withLibs = Path.Combine(work, "libs.apk");
        File.Copy(baseApk, withLibs, overwrite: true);
        using (var zip = ZipFile.Open(withLibs, ZipArchiveMode.Update))
        {
            zip.CreateEntryFromFile(dex, "classes.dex", CompressionLevel.Optimal);
            for (var i = 0; i < moreDex.Count; i++)
            {
                zip.CreateEntryFromFile(moreDex[i], $"classes{i + 2}.dex", CompressionLevel.Optimal);
            }

            foreach (var (name, file) in assets)
            {
                // The platform layer unpacks these (listed in assets/oneplatform-content.txt) into the app's working folder at start, which is its content root.
                zip.CreateEntryFromFile(file, "assets/" + name, CompressionLevel.Optimal);
            }
            foreach (var (abi, file) in libraries)
            {
                // Stored, not deflated: the system maps the library straight out of the package, and zipalign aligns stored entries only.
                zip.CreateEntryFromFile(file, $"lib/{abi}/lib{library}.so", CompressionLevel.NoCompression);
            }
        }

        var aligned = Path.Combine(work, "aligned.apk");
        await Tool(sdk.BuildTool("zipalign"), ["-f", "-P", "16", "4", withLibs, aligned], work, "zipalign_failed").ConfigureAwait(false);

        var apk = Path.Combine(Path.GetFullPath(output), $"{assembly}-{versionName}-android.apk");
        Directory.CreateDirectory(Path.GetDirectoryName(apk)!);
        string describe;
        var cert = signing.IsDebugKey ? ApkSigner.DebugKey(out var keyPath) : ApkSigner.LoadKeyStore(signing.KeyStore!, signing.Password);
        describe = signing.IsDebugKey ? "debug key" : "release key";
        var sha = ApkSigner.Sign(aligned, apk, cert);
        cert.Dispose();
        DeleteWork(work);
        return new ApkResult(apk, package, library, versionName, versionCode, abis, debuggable, describe, sha, new FileInfo(apk).Length);
    }

    private static async Task<bool> UsesFirebaseAsync(string project, string projectDir)
    {
        await Tool(DotnetHost.Path(), ["restore", project, "-nologo", "-v:q", "-p:OneAppSiblingSources=" + (Environment.GetEnvironmentVariable("OneAppSiblingSources") ?? "false")], projectDir, "restore_failed").ConfigureAwait(false);
        return Declarations.Firebase(await Installer.ReadProperties(project).ConfigureAwait(false));
    }

    /// <summary>What the Firebase adapter's build target produced for one package.</summary>
    private sealed record FirebaseParts(string Manifest, IReadOnlyList<string> Dex, IReadOnlyList<string> Resources, string ResourcePackages, string RJava)
    {
        /// <summary>The libraries' and glue's dex files, then the dex of the R classes the resource link generated.</summary>
        internal async Task<List<string>> AllDexAsync(AndroidSdk sdk, string work)
        {
            var javac = sdk.Javac ?? throw new CliException("jdk_missing", "Firebase Messaging needs a JDK (17 or newer) to compile its resource classes. Install one and set JAVA_HOME.", 2);
            var classes = Path.Combine(work, "firebase-rclasses");
            var dexDir = Path.Combine(work, "firebase-rdex");
            Directory.CreateDirectory(classes);
            Directory.CreateDirectory(dexDir);
            var sources = Directory.GetFiles(RJava, "*.java", SearchOption.AllDirectories);
            var all = new List<string>(Dex);
            if (sources.Length > 0)
            {
                await Tool(javac, [.. new[] { "--release", "8", "-Xlint:-options", "-g:none", "-cp", sdk.AndroidJar!, "-d", classes }, .. sources], work, "javac_failed").ConfigureAwait(false);
                var files = Directory.GetFiles(classes, "*.class", SearchOption.AllDirectories);
                await Tool(sdk.BuildTool("d8"), [.. new[] { "--release", "--min-api", MinSdk.ToString(CultureInfo.InvariantCulture), "--lib", sdk.AndroidJar!, "--output", dexDir }, .. files], work, "d8_failed",
                    new() { ["PATH"] = Path.GetDirectoryName(javac)! + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH") }).ConfigureAwait(false);
                all.Add(Path.Combine(dexDir, "classes.dex"));
            }

            return all;
        }
    }

    // Runs the adapter's OnePlatformFirebase target on the app's project (the package's targets are imported by its reference): it fetches the pinned libraries,
    // checks their hashes, dexes them and merges their manifest entries into ours. Needs the project restored, as every other read of it does.
    private static async Task<FirebaseParts> FirebaseAsync(string project, string package, string manifest, string work, string configuration, AndroidSdk sdk)
    {
        var outDir = Path.Combine(work, "firebase");
        Directory.CreateDirectory(outDir);
        var env = new Dictionary<string, string>();
        if (sdk.Javac is { } javac)
        {
            env["PATH"] = Path.GetDirectoryName(javac)! + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        }

        var json = await Tool(DotnetHost.Path(), ["msbuild", project, "-t:OnePlatformFirebase", "-nologo", "-v:q", "-p:Configuration=" + configuration, "-p:OnePlatformApplicationId=" + package,
            "-p:OnePlatformBaseManifest=" + manifest, "-p:OnePlatformFirebaseOut=" + outDir, "-p:OnePlatformAndroidHome=" + sdk.Home,
            "-p:OneAppSiblingSources=" + (Environment.GetEnvironmentVariable("OneAppSiblingSources") ?? "false"),
            "-getItem:OnePlatformFirebaseDex,OnePlatformFirebaseResource", "-getProperty:OnePlatformMergedManifest,OnePlatformFirebaseResourcePackages"], Path.GetDirectoryName(project)!, "firebase_failed", env).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json[json.IndexOf('{', StringComparison.Ordinal)..]);
        var root = doc.RootElement;
        static List<string> Files(JsonElement root, string name) => root.TryGetProperty("Items", out var items) && items.TryGetProperty(name, out var list)
            ? [.. list.EnumerateArray().Select(i => i.GetProperty("FullPath").GetString() ?? "").Where(f => f.Length > 0)]
            : [];
        var props = root.GetProperty("Properties");
        var merged = props.GetProperty("OnePlatformMergedManifest").GetString();
        if (string.IsNullOrEmpty(merged) || !File.Exists(merged))
        {
            throw new CliException("firebase_failed", "The Firebase adapter's build step produced no merged manifest.", 1);
        }

        var rjava = Path.Combine(work, "firebase-rjava");
        Directory.CreateDirectory(rjava);
        return new FirebaseParts(merged, Files(root, "OnePlatformFirebaseDex"), Files(root, "OnePlatformFirebaseResource"), props.GetProperty("OnePlatformFirebaseResourcePackages").GetString() ?? "", rjava);
    }

    // The build's scratch folder (the publishes, the unpacked resources) sits beside the package until the package is written; after that it is only clutter
    // next to the file to hand out. A failed build keeps it, since its files show what went wrong.
    private static void DeleteWork(string work)
    {
        try
        {
            Directory.Delete(work, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left behind; the next build starts by clearing it.
        }
    }

    /// <summary>The name that lists the unpacked assets, which the platform layer reads at start.</summary>
    internal const string ContentList = "oneplatform-content.txt";

    /// <summary>
    /// The files a publish marked as app assets, as (name inside the package, file on disk), with the list the platform layer needs to find them.
    /// </summary>
    internal static List<(string Name, string File)> AppAssets(string publishDir, Action<string> log)
    {
        var result = AppAssetList.Read(publishDir);
        if (result.Count > 0)
        {
            var list = Path.Combine(publishDir, ContentList);
            File.WriteAllText(list, string.Join('\n', result.Select(a => a.Name)) + "\n");
            log($"packaging {result.Count} asset file(s)");
            result.Add((ContentList, list));
        }

        return result;
    }

    /// <summary>
    /// The dex of the platform's activity class. The platform package carries it prebuilt when it can; otherwise its Java source is compiled with the
    /// JDK's javac and the SDK's d8 (a JDK is needed only then).
    /// </summary>
    private static async Task<string> ActivityDexAsync(string activityDir, string work, AndroidSdk sdk)
    {
        if (Directory.Exists(activityDir) && Directory.GetFiles(activityDir, "*.dex").FirstOrDefault() is { } prebuilt)
        {
            return prebuilt;
        }

        var source = (Directory.Exists(activityDir) ? Directory.GetFiles(activityDir, "*.java").FirstOrDefault() : null)
            ?? throw new CliException("activity_missing", $"The publish left no activity class in {activityDir}; RecursiveAI.OnePlatform 1.1 or newer is needed.", 1);
        var javac = sdk.Javac ?? throw new CliException("jdk_missing",
            "This RecursiveAI.OnePlatform package carries the Android activity as Java source, which needs a JDK (17 or newer) to compile. Install one and set JAVA_HOME, or use a OnePlatform package that carries the prebuilt classes.dex.", 2);
        var classes = Path.Combine(work, "activity-classes");
        var dexDir = Path.Combine(work, "activity-dex");
        Directory.CreateDirectory(classes);
        Directory.CreateDirectory(dexDir);
        await Tool(javac, ["--release", "8", "-Xlint:-options", "-cp", sdk.AndroidJar!, "-d", classes, source], work, "javac_failed").ConfigureAwait(false);
        var files = Directory.GetFiles(classes, "*.class", SearchOption.AllDirectories);
        await Tool(sdk.BuildTool("d8"), [.. new[] { "--min-api", MinSdk.ToString(CultureInfo.InvariantCulture), "--lib", sdk.AndroidJar!, "--output", dexDir }, .. files], work, "d8_failed",
            new() { ["PATH"] = Path.GetDirectoryName(javac)! + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH") }).ConfigureAwait(false);
        return Path.Combine(dexDir, "classes.dex");
    }

    /// <summary>1.2.3 becomes 10203, so a newer version always has a higher code; <c>OneAppAndroidVersionCode</c> overrides it.</summary>
    internal static int VersionCode(string? explicitCode, string version)
    {
        if (!string.IsNullOrEmpty(explicitCode))
        {
            return int.TryParse(explicitCode, NumberStyles.None, CultureInfo.InvariantCulture, out var c) && c > 0
                ? c
                : throw new CliException("bad_version_code", $"'{explicitCode}' is not a version code (a positive whole number below 2100000000).", 2);
        }

        var core = version.Split('-', '+')[0].Split('.');
        var n = 0;
        for (var i = 0; i < 3; i++)
        {
            var part = i < core.Length && int.TryParse(core[i], NumberStyles.None, CultureInfo.InvariantCulture, out var x) ? Math.Min(x, 99) : 0;
            n = (n * 100) + part;
        }

        return Math.Max(n, 1);
    }

    internal static int TargetSdk(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return DefaultTargetSdk;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var level) && level is >= MinSdk and < 100
            ? level
            : throw new CliException("bad_target_sdk", $"'{text}' is not a target SDK level (a number from {MinSdk}).", 2);
    }

    /// <summary>The manifest text: one launcher activity, the platform's activity class (a NativeActivity), loading the app's library.</summary>
    internal static string Manifest(string package, string label, string library, bool debuggable, bool internet, string[] permissions, string orientation, bool icon, IReadOnlyList<string>? schemes = null, bool push = false, bool firebase = false, IReadOnlyList<Declarations.DocType>? documents = null, AndroidCleartext? cleartext = null)
    {
        static string X(string s) => SecurityElement.Escape(s) ?? "";
        var sb = new StringBuilder();
        sb.Append("<?xml version='1.0' encoding='utf-8'?>\n");
        sb.Append($"<manifest xmlns:android='http://schemas.android.com/apk/res/android' package='{X(package)}'>\n");
        // A phone needs no touch screen declared as required: a tablet, a TV or a desktop-class device with a mouse can run the app too.
        sb.Append("  <uses-feature android:name='android.hardware.touchscreen' android:required='false'/>\n");
        var all = new List<string>(permissions.Distinct(StringComparer.Ordinal));
        if (push)
        {
            // The receiver takes what Google Play services delivers; the shade notification it shows when the app is away needs the notification permission.
            foreach (var perm in new[] { "com.google.android.c2dm.permission.RECEIVE", "android.permission.POST_NOTIFICATIONS" })
            {
                if (!all.Contains(perm, StringComparer.Ordinal))
                {
                    all.Add(perm);
                }
            }
        }
        if (internet && !all.Contains("android.permission.INTERNET", StringComparer.Ordinal))
        {
            // Development builds listen on a loopback socket for the tools; a socket needs the permission even without a network.
            all.Add("android.permission.INTERNET");
        }

        foreach (var perm in all)
        {
            sb.Append($"  <uses-permission android:name='{X(perm)}'/>\n");
        }

        sb.Append($"  <application android:label='{X(label)}' android:hasCode='true' android:allowBackup='false' android:debuggable='{(debuggable ? "true" : "false")}'");
        if (cleartext is { Everywhere: true })
        {
            sb.Append(" android:usesCleartextTraffic='true'");
        }
        else if (cleartext is { Hosts.Count: > 0 })
        {
            sb.Append($" android:networkSecurityConfig='@xml/{AndroidCleartext.ConfigName}'");
        }

        if (icon)
        {
            sb.Append(" android:icon='@mipmap/ic_launcher' android:roundIcon='@mipmap/ic_launcher'");
        }

        sb.Append(">\n");
        // Back stays a key the app reads (the window's back request); the platform's own callback would finish the activity as well.
        sb.Append($"    <activity android:name='{ActivityClass}' android:label='{X(label)}' android:exported='true' android:launchMode='singleTask' android:screenOrientation='{X(orientation)}'\n");
        sb.Append($"        android:enableOnBackInvokedCallback='false' android:windowSoftInputMode='adjustNothing'\n");
        sb.Append("        android:theme='@android:style/Theme.DeviceDefault.NoActionBar'\n");
        sb.Append($"        android:configChanges='{ConfigChanges}'>\n");
        sb.Append($"      <meta-data android:name='android.app.lib_name' android:value='{X(library)}'/>\n");
        sb.Append("      <intent-filter><action android:name='android.intent.action.MAIN'/><category android:name='android.intent.category.LAUNCHER'/></intent-filter>\n");
        sb.Append(Declarations.AndroidIntentFilters(schemes ?? []));
        sb.Append(Declarations.AndroidDocumentFilters(documents ?? []));
        sb.Append("    </activity>\n");
        if (documents is { Count: > 0 })
        {
            // Keeps the read grant of a document the person opened with the app across restarts, so it can be reopened from a recent list.
            sb.Append("    <meta-data android:name='oneplatform.persistOpenedDocuments' android:value='true'/>\n");
        }

        // Serves the files an app shares (AppShell.ShareAsync): the receiving app opens a content address here under a read grant the chooser gives it.
        sb.Append($"    <provider android:name='{ShareProviderClass}' android:authorities='{X(package)}.oneplatform.share' android:exported='false' android:grantUriPermissions='true'/>\n");
        if (push && !firebase)
        {
            // With the Firebase adapter its own receiver takes the messages, and the merged manifest brings it in.
            sb.Append($"    <receiver android:name='{PushReceiverClass}' android:exported='true' android:permission='com.google.android.c2dm.permission.SEND'>\n");
            sb.Append("      <intent-filter>\n        <action android:name='com.google.android.c2dm.intent.RECEIVE'/>\n        <action android:name='com.google.android.c2dm.intent.REGISTRATION'/>\n");
            sb.Append($"        <category android:name='{X(package)}'/>\n      </intent-filter>\n    </receiver>\n");
        }

        sb.Append("  </application>\n");
        if (push)
        {
            // Package visibility (Android 11 and later): the app must be allowed to see Google Play services to register through it.
            sb.Append("  <queries><package android:name='com.google.android.gms'/></queries>\n");
        }

        sb.Append("</manifest>\n");
        return sb.ToString();
    }

    // The app's PNG becomes the adaptive icon's foreground, inset so the whole picture stays inside the part every launcher shows (the middle
    // 72 dp of the 108 dp layer); the background is one colour.
    private static void WriteIconResources(string res, string icon, string background)
    {
        if (!(background.Length is 4 or 7 or 9 && background[0] == '#' && background.Skip(1).All(Uri.IsHexDigit)))
        {
            throw new CliException("bad_icon_background", $"'{background}' is not a colour like #FFFFFF (OneAppAndroidIconBackground).", 2);
        }

        Directory.CreateDirectory(Path.Combine(res, "mipmap-anydpi-v26"));
        Directory.CreateDirectory(Path.Combine(res, "drawable"));
        Directory.CreateDirectory(Path.Combine(res, "drawable-nodpi"));
        File.Copy(icon, Path.Combine(res, "drawable-nodpi", "ic_launcher_art.png"), overwrite: true);
        File.WriteAllText(Path.Combine(res, "drawable", "ic_launcher_foreground.xml"),
            "<?xml version='1.0' encoding='utf-8'?>\n<inset xmlns:android='http://schemas.android.com/apk/res/android' android:drawable='@drawable/ic_launcher_art' android:inset='18%'/>\n");
        File.WriteAllText(Path.Combine(res, "mipmap-anydpi-v26", "ic_launcher.xml"),
            $"<?xml version='1.0' encoding='utf-8'?>\n<adaptive-icon xmlns:android='http://schemas.android.com/apk/res/android'>\n  <background android:drawable='{SecurityElement.Escape("@color/ic_launcher_background")}'/>\n  <foreground android:drawable='@drawable/ic_launcher_foreground'/>\n</adaptive-icon>\n");
        Directory.CreateDirectory(Path.Combine(res, "values"));
        File.WriteAllText(Path.Combine(res, "values", "colors.xml"),
            $"<?xml version='1.0' encoding='utf-8'?>\n<resources><color name='ic_launcher_background'>{background}</color></resources>\n");
    }

    /// <summary>Runs a build tool and throws its output when it fails.</summary>
    internal static async Task<string> Tool(string program, IEnumerable<string> args, string dir, string code, Dictionary<string, string>? env = null)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir };
        foreach (var a in args)
        {
            start.ArgumentList.Add(a);
        }

        if (env is not null)
        {
            foreach (var (k, v) in env)
            {
                start.Environment[k] = v;
            }
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new CliException(code, program + " could not be started.", 1);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new CliException(code, $"{program} could not be started: {ex.Message}", program == "adb" ? 3 : 1);
        }

        using (process)
        {
            var outTask = process.StandardOutput.ReadToEndAsync();
            var errTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync().ConfigureAwait(false);
            var output = await outTask.ConfigureAwait(false);
            var error = await errTask.ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                var text = (error + output).Trim();
                throw new CliException(code, $"{Path.GetFileName(program)} failed (exit {process.ExitCode}): {(text.Length > 4000 ? text[^4000..] : text)}", 1);
            }

            return output;
        }
    }
}
