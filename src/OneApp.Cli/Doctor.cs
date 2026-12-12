using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace OneApp.Cli;

/// <summary>What <see cref="Doctor"/> asks of the machine, so a test can show a machine with and without the tools.</summary>
internal interface IDoctorProbe
{
    /// <summary>The operating system: <c>linux</c>, <c>windows</c> or <c>macos</c>.</summary>
    string Os { get; }

    /// <summary>The value of an environment variable, or null.</summary>
    string? Env(string name);

    /// <summary>The full path of a program found in the folders of PATH, or null.</summary>
    string? Which(string program);

    /// <summary>True when the file exists.</summary>
    bool FileExists(string path);

    /// <summary>True when the folder exists.</summary>
    bool DirectoryExists(string path);

    /// <summary>The names of a folder's subfolders, or none when it does not exist.</summary>
    IReadOnlyList<string> Subfolders(string path);

    /// <summary>Runs a program and returns its standard output, or null when it could not be started or failed.</summary>
    string? Run(string program, params string[] arguments);
}

/// <summary>The probe for the machine the tool is running on.</summary>
internal sealed class LocalProbe : IDoctorProbe
{
    public string Os => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    public string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;

    public string? Which(string program)
    {
        var names = OperatingSystem.IsWindows() ? new[] { program + ".exe", program + ".cmd", program + ".bat", program } : [program];
        foreach (var dir in (Env("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in names)
            {
                var candidate = Path.Combine(dir.Trim('"'), name);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public IReadOnlyList<string> Subfolders(string path) =>
        Directory.Exists(path) ? [.. Directory.EnumerateDirectories(path).Select(d => Path.GetFileName(d))] : [];

    public string? Run(string program, params string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            foreach (var a in arguments)
            {
                start.ArgumentList.Add(a);
            }

            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEndAsync();
            process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(20_000))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            return process.ExitCode == 0 ? output.GetAwaiter().GetResult() : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}

/// <summary>Records one check.</summary>
internal delegate void AddCheck(string target, string needed, string name, bool found, string detail, string? install, bool required = true);

/// <summary>One thing the tool looked for.</summary>
/// <param name="Target">What it is needed for: <c>all</c>, <c>linux</c>, <c>windows</c>, <c>macos</c>, <c>android</c>, <c>ios</c> or <c>browser</c>.</param>
/// <param name="Needed">The step that needs it: <c>build</c>, <c>run</c>, <c>aot</c> (NativeAOT publish, which <c>install</c> and <c>package</c> do) or <c>package</c>.</param>
/// <param name="Name">What is looked for.</param>
/// <param name="Found">True when it is here.</param>
/// <param name="Required">False for a tool that only makes something easier.</param>
/// <param name="Detail">Where it is, or what is missing.</param>
/// <param name="Install">How to get it when it is missing.</param>
internal sealed record DoctorCheck(string Target, string Needed, string Name, bool Found, bool Required, string Detail, string? Install);

/// <summary>
/// <c>oneapp doctor</c>: looks for what each kind of build needs (the .NET SDK, a native toolchain for NativeAOT, the Android SDK and NDK, Xcode, the
/// WebAssembly tools) and says what is present, what is missing and how to install it, before a long build fails halfway.
/// </summary>
internal static class Doctor
{
    private const int MinSdkMajor = 10;

    private static readonly string[] VulkanLoaders = ["/usr/lib/x86_64-linux-gnu/libvulkan.so.1", "/usr/lib64/libvulkan.so.1", "/usr/lib/libvulkan.so.1", "/usr/lib/aarch64-linux-gnu/libvulkan.so.1"];

    private static readonly string[] ChromeNames = ["google-chrome", "google-chrome-stable", "chromium", "chromium-browser", "chrome"];

    public static int Run(CliArgs args)
    {
        var only = args.Option("target");
        if (only is not null && only is not ("linux" or "windows" or "macos" or "android" or "ios" or "browser"))
        {
            throw new CliException("usage", $"--target is one of linux, windows, macos, android, ios, browser (got '{only}').", 2);
        }

        var checks = Check(new LocalProbe(), only);
        Console.Out.WriteLine(args.Flag("text") ? Text(checks) : Json(checks));

        // The exit code says whether everything a build for the asked targets needs is here, so a script can gate on it.
        return checks.Any(c => c is { Required: true, Found: false }) ? 1 : 0;
    }

    /// <summary>Runs every check that applies to this machine. <paramref name="only"/> keeps one target's checks (and the ones every target needs).</summary>
    internal static List<DoctorCheck> Check(IDoctorProbe probe, string? only = null)
    {
        var all = new List<DoctorCheck>();
        var os = probe.Os;

        void Add(string target, string needed, string name, bool found, string detail, string? install, bool required = true) =>
            all.Add(new DoctorCheck(target, needed, name, found, required, detail, found ? null : install));
        AddCheck add = Add;

        // The .NET SDK: every build.
        var sdk = DotnetSdk(probe);
        add("all", "build", ".NET SDK " + MinSdkMajor + " or newer", sdk.Ok, sdk.Detail,
            "Install the .NET " + MinSdkMajor + " SDK from https://dotnet.microsoft.com/download (or with the dotnet-install script), then put it on PATH or set DOTNET_ROOT.");

        // Desktop targets build for the system the tool runs on (NativeAOT does not cross-link), plus what packaging needs.
        if (os == "linux")
        {
            LinuxChecks(probe, add);
        }
        else if (os == "windows")
        {
            WindowsChecks(probe, add);
        }
        else
        {
            MacChecks(probe, add);
        }

        AndroidChecks(probe, os, add);
        if (os == "macos")
        {
            IosChecks(probe, add);
        }
        else
        {
            add("ios", "package", "Xcode", false, "iOS builds run on a Mac.", "Use a Mac with Xcode installed from the App Store; `oneapp package --format ipa` and `oneapp run --ios` need it.", required: false);
        }

        BrowserChecks(probe, sdk.Ok, add);

        if (only is not null)
        {
            all.RemoveAll(c => c.Target != "all" && c.Target != only);
        }

        return all;
    }

    private static (bool Ok, string Detail) DotnetSdk(IDoctorProbe probe)
    {
        string? dotnet = null;
        try
        {
            dotnet = DotnetHost.Path();
        }
        catch (CliException)
        {
            dotnet = probe.Which("dotnet");
        }

        if (dotnet is null)
        {
            return (false, "dotnet was not found on PATH, in DOTNET_ROOT or in the usual install folders.");
        }

        var version = probe.Run(dotnet, "--version")?.Trim();
        if (version is null)
        {
            return (false, dotnet + " did not report a version; it may be a runtime without the SDK.");
        }

        var major = int.TryParse(version.Split('.')[0], out var m) ? m : 0;
        return major >= MinSdkMajor ? (true, version + " at " + dotnet) : (false, version + " at " + dotnet + " is older than " + MinSdkMajor + ".");
    }

    private static void LinuxChecks(IDoctorProbe probe, AddCheck add)
    {
        var display = probe.Env("WAYLAND_DISPLAY") ?? probe.Env("DISPLAY");
        add("linux", "run", "a display (WAYLAND_DISPLAY or DISPLAY)", display is not null,
            display is null ? "No window system is reachable from this shell; an app started here runs on the headless backend and opens no window." : "found " + display,
            "Run from a desktop session. For tests and CI use `oneapp run <project> --headless`, which needs no display.", false);

        // The .NET native compiler's own rule (Microsoft.NETCore.Native.Unix.targets): the linker driver is `clang`, and when no `clang` is on PATH it uses `gcc`.
        // A versioned name such as clang-18 is not looked for, so it does not count. The symbol stripper follows the driver: llvm-objcopy or objcopy for clang, objcopy for gcc.
        var clang = probe.Which("clang");
        var gcc = probe.Which("gcc");
        add("linux", "aot", "clang or gcc (the NativeAOT linker driver)", clang is not null || gcc is not null,
            clang ?? gcc ?? "Neither clang nor gcc was found on PATH.",
            "Debian/Ubuntu: sudo apt install clang (or gcc). Fedora: sudo dnf install clang (or gcc). Arch: sudo pacman -S clang (or gcc). A compiler that is only installed under a versioned name (clang-18) needs a `clang` link on PATH.");

        var objcopy = probe.Which("objcopy") ?? (clang is not null ? probe.Which("llvm-objcopy") : null);
        add("linux", "aot", "binutils (objcopy, to split debug symbols)", objcopy is not null, objcopy ?? "objcopy was not found on PATH.",
            "Debian/Ubuntu: sudo apt install binutils. Fedora: sudo dnf install binutils.");

        // No zlib check: the NativeAOT runtime pack for linux-x64 and linux-arm64 carries its own libz.a, and the publish links the system zlib
        // (which needs zlib.h and libz) only when that file is missing from the pack.

        // The GPU path: an app without a driver falls back to the CPU rasterizer on its own, so this is good to have, not required.
        var vulkan = VulkanLoaders.FirstOrDefault(probe.FileExists);
        add("linux", "run", "Vulkan loader (libvulkan.so.1), for GPU drawing", vulkan is not null, vulkan ?? "No Vulkan loader found; windows are drawn on the CPU.",
            "Debian/Ubuntu: sudo apt install libvulkan1 and your GPU's Mesa or vendor driver. Without it the app still runs.", false);

        add("linux", "package", ".deb and AppImage packaging", true, "written by oneapp itself; nothing to install", null, false);
    }

    private static void WindowsChecks(IDoctorProbe probe, AddCheck add)
    {
        var pf86 = probe.Env("ProgramFiles(x86)") ?? @"C:\Program Files (x86)";
        var vswhere = Path.Combine(pf86, "Microsoft Visual Studio", "Installer", "vswhere.exe");
        string? tools = null;
        if (probe.FileExists(vswhere))
        {
            tools = probe.Run(vswhere, "-latest", "-products", "*", "-requires", "Microsoft.VisualStudio.Component.VC.Tools.x86.x64", "-property", "installationPath")?.Trim();
            if (string.IsNullOrEmpty(tools))
            {
                tools = null;
            }
        }

        add("windows", "aot", "MSVC build tools (C++ x64/x86 build tools, for the NativeAOT linker)", tools is not null,
            tools is not null ? "found at " + tools : probe.FileExists(vswhere) ? "Visual Studio or Build Tools is installed without the C++ workload." : "Visual Studio Build Tools were not found.",
            "Install 'Build Tools for Visual Studio' and tick the workload 'Desktop development with C++' (or: winget install Microsoft.VisualStudio.2022.BuildTools --override \"--add Microsoft.VisualStudio.Workload.VCTools --includeRecommended\").");

        var kits = probe.Env("ProgramFiles(x86)") is { } p ? Path.Combine(p, "Windows Kits", "10", "Lib") : @"C:\Program Files (x86)\Windows Kits\10\Lib";
        var sdkVersions = probe.Subfolders(kits);
        add("windows", "aot", "Windows 10/11 SDK (libraries for the linker)", sdkVersions.Count > 0, sdkVersions.Count > 0 ? "found " + string.Join(", ", sdkVersions.Take(3)) : "No Windows SDK under " + kits + ".",
            "It comes with the C++ workload above, or install it from Visual Studio Installer ('Windows 11 SDK').");

        var signtool = probe.Which("signtool");
        add("windows", "package", "signtool (only to sign an MSIX with a certificate from the Windows SDK)", signtool is not null, signtool ?? "signtool was not found; oneapp signs a .msix itself from a --cert file.",
            "Part of the Windows SDK. Not needed for --cert FILE signing or unsigned packages.", false);
    }

    private static void MacChecks(IDoctorProbe probe, AddCheck add)
    {
        var path = probe.Run("xcode-select", "-p")?.Trim();
        add("macos", "aot", "Xcode or the Command Line Tools (clang, the linker, the macOS SDK)", !string.IsNullOrEmpty(path), string.IsNullOrEmpty(path) ? "xcode-select reports no developer folder." : "found at " + path,
            "Run: xcode-select --install (Command Line Tools), or install Xcode from the App Store and run: sudo xcode-select -s /Applications/Xcode.app/Contents/Developer.");

        var codesign = probe.Which("codesign");
        add("macos", "package", "codesign (signing an app bundle)", codesign is not null, codesign ?? "codesign was not found.", "It is part of the Command Line Tools: xcode-select --install.");

        var hdiutil = probe.Which("hdiutil");
        add("macos", "package", "hdiutil (disk images)", hdiutil is not null, hdiutil ?? "hdiutil was not found.", "It is part of macOS.", false);
    }

    private static void IosChecks(IDoctorProbe probe, AddCheck add)
    {
        var xcrun = probe.Which("xcrun");
        var simctl = xcrun is null ? null : probe.Run(xcrun, "--find", "simctl")?.Trim();
        add("ios", "package", "Xcode with the iOS SDK (xcrun simctl)", !string.IsNullOrEmpty(simctl), string.IsNullOrEmpty(simctl) ? "xcrun does not find simctl; only the Command Line Tools may be installed." : "found " + simctl,
            "Install Xcode from the App Store, open it once to accept the licence, then: sudo xcode-select -s /Applications/Xcode.app/Contents/Developer.", false);
        var sdk = xcrun is null ? null : probe.Run(xcrun, "--sdk", "iphoneos", "--show-sdk-path")?.Trim();
        add("ios", "package", "iPhoneOS SDK", !string.IsNullOrEmpty(sdk), string.IsNullOrEmpty(sdk) ? "no iPhoneOS SDK." : "found " + sdk,
            "Xcode > Settings > Components: install the iOS platform.", false);
    }

    private static void AndroidChecks(IDoctorProbe probe, string os, AddCheck add)
    {
        var home = probe.Env("USERPROFILE") ?? probe.Env("HOME") ?? "";
        var candidates = new[]
        {
            probe.Env("ANDROID_HOME"), probe.Env("ANDROID_SDK_ROOT"),
            Path.Combine(home, "Android", "Sdk"), Path.Combine(home, "Library", "Android", "sdk"), Path.Combine(home, "android-sdk"),
        };
        var sdk = candidates.FirstOrDefault(c => !string.IsNullOrEmpty(c) && probe.DirectoryExists(c));
        const string Get = "Install the Android command-line tools (https://developer.android.com/studio#command-line-tools-only), set ANDROID_HOME to the folder, then run sdkmanager ";
        add("android", "package", "Android SDK folder (ANDROID_HOME)", sdk is not null, sdk ?? "No SDK found in ANDROID_HOME, ANDROID_SDK_ROOT or the usual folders.",
            Get + "\"build-tools;36.0.0\" \"platforms;android-36\" \"platform-tools\" \"ndk;27.2.12479018\".", false);

        var buildTools = sdk is null ? [] : probe.Subfolders(Path.Combine(sdk, "build-tools"));
        add("android", "package", "build-tools (aapt2, zipalign)", buildTools.Count > 0, buildTools.Count > 0 ? "found " + string.Join(", ", buildTools.Take(3)) : "no build-tools folder.", "sdkmanager \"build-tools;36.0.0\"", false);

        var platforms = sdk is null ? [] : probe.Subfolders(Path.Combine(sdk, "platforms"));
        add("android", "package", "an Android platform (android.jar)", platforms.Count > 0, platforms.Count > 0 ? "found " + string.Join(", ", platforms.Take(3)) : "no platforms folder.", "sdkmanager \"platforms;android-36\"", false);

        var ndkFolder = probe.Env("ANDROID_NDK");
        var ndks = sdk is null ? [] : probe.Subfolders(Path.Combine(sdk, "ndk"));
        var ndkFound = (ndkFolder is not null && probe.DirectoryExists(ndkFolder)) || ndks.Count > 0;
        add("android", "aot", "Android NDK (links the NativeAOT library)", ndkFound, ndkFound ? "found " + (ndkFolder ?? string.Join(", ", ndks.Take(3))) : "no NDK under ndk/ and ANDROID_NDK is not set.", "sdkmanager \"ndk;27.2.12479018\"", false);
        if (os != "linux")
        {
            add("android", "aot", "a Linux x86-64 computer (the NDK link step)", false, "Packaging an Android app runs the NDK's Linux x86-64 toolchain; on " + os + " build the package on Linux.", "Use a Linux x86-64 machine or CI job for `oneapp package --format apk|aab`.", false);
        }

        var javaHome = probe.Env("JAVA_HOME");
        var exe = os == "windows" ? "javac.exe" : "javac";
        var javac = javaHome is not null && probe.FileExists(Path.Combine(javaHome, "bin", exe)) ? Path.Combine(javaHome, "bin", exe) : probe.Which("javac");
        add("android", "package", "a JDK (javac), when the platform package does not carry a prebuilt activity", javac is not null, javac ?? "javac was not found; it is needed only if the activity must be compiled.",
            "Install a JDK 17 or newer (Debian/Ubuntu: sudo apt install openjdk-17-jdk-headless) or set JAVA_HOME.", false);

        var sdkAdb = sdk is not null && probe.FileExists(Path.Combine(sdk, "platform-tools", os == "windows" ? "adb.exe" : "adb"));
        var adb = sdkAdb ? "in the SDK's platform-tools" : probe.Which("adb");
        add("android", "run", "adb (install and run on a phone or emulator)", adb is not null, adb ?? "adb was not found.", "sdkmanager \"platform-tools\"", false);
    }

    private static void BrowserChecks(IDoctorProbe probe, bool sdkOk, AddCheck add)
    {
        var dotnet = probe.Which("dotnet");
        string? workloads = sdkOk && dotnet is not null ? probe.Run(dotnet, "workload", "list") : null;
        var wasm = workloads is not null && workloads.Contains("wasm-tools", StringComparison.Ordinal);
        add("browser", "build", "wasm-tools workload (publish a browser-wasm site: AOT, native relinking, trimming)", wasm,
            wasm ? "installed" : workloads is null ? "could not list workloads (is dotnet on PATH?)." : "the wasm-tools workload is not installed.",
            "Run: dotnet workload install wasm-tools (needs write access to the SDK folder; for a user-local SDK it needs no admin rights).", false);

        var chrome = ChromeNames.Select(probe.Which).FirstOrDefault(p => p is not null);
        add("browser", "run", "Chrome or Chromium (to try the page and for headless checks)", chrome is not null, chrome ?? "no Chrome or Chromium on PATH; any browser can open the page, only the scripts in tools/web need Chrome.",
            "Install Google Chrome or Chromium from your package manager.", false);
    }

    private static string Json(List<DoctorCheck> checks)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("os", checks.Count > 0 ? OsName() : "");
            w.WriteBoolean("ready", !checks.Any(c => c is { Required: true, Found: false }));
            w.WriteStartArray("checks");
            foreach (var c in checks)
            {
                w.WriteStartObject();
                w.WriteString("target", c.Target);
                w.WriteString("needed", c.Needed);
                w.WriteString("name", c.Name);
                w.WriteString("status", c.Found ? "present" : c.Required ? "missing" : "not_found");
                w.WriteBoolean("required", c.Required);
                w.WriteString("detail", c.Detail);
                if (c.Install is not null)
                {
                    w.WriteString("install", c.Install);
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static string OsName() => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    private static string Text(List<DoctorCheck> checks)
    {
        var sb = new StringBuilder();
        foreach (var group in checks.GroupBy(c => c.Target))
        {
            sb.Append(group.Key == "all" ? "every target" : group.Key).Append('\n');
            foreach (var c in group)
            {
                var mark = c.Found ? "ok     " : c.Required ? "MISSING" : "absent ";
                sb.Append("  ").Append(mark).Append("  ").Append(c.Name).Append(" [").Append(c.Needed).Append("]\n");
                sb.Append("           ").Append(c.Detail).Append('\n');
                if (c.Install is not null)
                {
                    sb.Append("           install: ").Append(c.Install).Append('\n');
                }
            }
        }

        sb.Append("\nMISSING: `oneapp install` and `oneapp package` for this computer fail without it. absent: only that target (Android, iOS, browser) or extra is unavailable.\n");
        return sb.ToString().TrimEnd();
    }
}
