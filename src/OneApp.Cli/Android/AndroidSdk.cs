
namespace OneApp.Cli.Android;

/// <summary>The Android SDK and NDK folders a build needs, found from <c>--sdk</c>, <c>ANDROID_HOME</c>, <c>ANDROID_SDK_ROOT</c> or the usual install places.</summary>
internal sealed class AndroidSdk
{
    private AndroidSdk(string home, string buildTools, string? androidJar, string? ndk)
    {
        Home = home;
        BuildTools = buildTools;
        AndroidJar = androidJar;
        Ndk = ndk;
    }

    /// <summary>The SDK folder.</summary>
    public string Home { get; }

    /// <summary>The newest build-tools folder: aapt2 and zipalign.</summary>
    public string BuildTools { get; }

    /// <summary>The platform's android.jar, which resources are linked against; null when no platform is installed.</summary>
    public string? AndroidJar { get; }

    /// <summary>The NDK folder, which links the NativeAOT library; null when none is installed.</summary>
    public string? Ndk { get; }

    /// <summary>The JDK's javac (from <c>JAVA_HOME</c>, else on PATH), or null when there is none.</summary>
    public string? Javac { get; } = FindJavac();

    private static string? FindJavac()
    {
        var exe = OperatingSystem.IsWindows() ? "javac.exe" : "javac";
        var candidates = new List<string>();
        if (Environment.GetEnvironmentVariable("JAVA_HOME") is { Length: > 0 } jh)
        {
            candidates.Add(System.IO.Path.Combine(jh, "bin", exe));
        }

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            candidates.Add(System.IO.Path.Combine(dir, exe));
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>The adb program: the SDK's platform-tools, else the one on PATH.</summary>
    public string Adb => File.Exists(Path.Combine(Home, "platform-tools", "adb")) ? Path.Combine(Home, "platform-tools", "adb") : "adb";

    /// <summary>A program of the build-tools folder.</summary>
    public string BuildTool(string name) => Path.Combine(BuildTools, name);

    /// <summary>Finds the SDK. The error names what to install, since a missing piece is the usual first failure.</summary>
    /// <param name="option">The <c>--sdk</c> value, if any.</param>
    /// <param name="needNdk">True when the NativeAOT library is built, which links with the NDK.</param>
    internal static AndroidSdk Find(string? option, bool needNdk)
    {
        var home = FirstExisting(option, Environment.GetEnvironmentVariable("ANDROID_HOME"), Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Android", "Sdk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Android", "sdk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "android-sdk"))
            ?? throw new CliException("android_sdk_missing",
                "The Android SDK was not found. Set ANDROID_HOME (or pass --sdk FOLDER) to a folder with build-tools, platforms, platform-tools and ndk; the command-line tools' sdkmanager installs them: sdkmanager \"build-tools;36.0.0\" \"platforms;android-36\" \"platform-tools\" \"ndk;27.2.12479018\".", 2);
        var buildTools = Newest(Path.Combine(home, "build-tools"), "")
            ?? throw new CliException("android_sdk_incomplete", $"{home} has no build-tools. Install them with: sdkmanager \"build-tools;36.0.0\".", 2);
        if (!File.Exists(Path.Combine(buildTools, "aapt2")) && !File.Exists(Path.Combine(buildTools, "aapt2.exe")))
        {
            throw new CliException("android_sdk_incomplete", $"{buildTools} has no aapt2. Install build-tools with: sdkmanager \"build-tools;36.0.0\".", 2);
        }

        var platform = Newest(Path.Combine(home, "platforms"), "android-");
        var jar = platform is null ? null : Path.Combine(platform, "android.jar");
        if (jar is null || !File.Exists(jar))
        {
            throw new CliException("android_sdk_incomplete", $"{home} has no platform. Install one with: sdkmanager \"platforms;android-36\".", 2);
        }

        var ndk = Environment.GetEnvironmentVariable("ANDROID_NDK") is { Length: > 0 } fromEnv && Directory.Exists(fromEnv) ? fromEnv : Newest(Path.Combine(home, "ndk"), "");
        if (needNdk && (ndk is null || !File.Exists(Path.Combine(ndk, "toolchains", "llvm", "prebuilt", "linux-x86_64", "bin", "clang"))))
        {
            throw new CliException("android_ndk_missing",
                $"No Android NDK under {home}/ndk (or ANDROID_NDK). Install one with: sdkmanager \"ndk;27.2.12479018\". The NativeAOT library for Android is linked with the NDK's Linux x86-64 toolchain, so packaging runs on Linux x86-64.", 2);
        }

        return new AndroidSdk(home, buildTools, jar, ndk);
    }

    private static string? FirstExisting(params string?[] folders) => folders.FirstOrDefault(f => !string.IsNullOrEmpty(f) && Directory.Exists(f));

    // The highest version-numbered subfolder; "android-36" style names compare by their number.
    private static string? Newest(string folder, string prefix)
    {
        if (!Directory.Exists(folder))
        {
            return null;
        }

        return Directory.EnumerateDirectories(folder)
            .Select(d => (Path: d, Version: ParseVersion(System.IO.Path.GetFileName(d), prefix)))
            .Where(x => x.Version is not null)
            .OrderByDescending(x => x.Version)
            .Select(x => x.Path)
            .FirstOrDefault();
    }

    private static Version? ParseVersion(string name, string prefix)
    {
        if (!name.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var text = name[prefix.Length..];
        if (!text.Contains('.', StringComparison.Ordinal))
        {
            text += ".0";
        }

        return Version.TryParse(text, out var v) ? v : null;
    }
}
