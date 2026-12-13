using System.Text.Json;

namespace OneApp.Cli.Tests;

/// <summary><c>oneapp doctor</c> on made-up machines: one with everything, one with nothing.</summary>
public sealed class DoctorTests
{
    private sealed class Machine(string os) : IDoctorProbe
    {
        public Dictionary<string, string> Environment { get; } = [];

        public HashSet<string> Programs { get; } = [];

        public HashSet<string> Files { get; } = [];

        public HashSet<string> Folders { get; } = [];

        public Dictionary<string, string> Output { get; } = [];

        public string Os => os;

        public string? Env(string name) => Environment.GetValueOrDefault(name);

        public string? Which(string program) => Programs.Contains(program) ? "/usr/bin/" + program : null;

        public bool FileExists(string path) => Files.Contains(path.Replace('\\', '/'));

        public bool DirectoryExists(string path) => Folders.Contains(path.Replace('\\', '/'));

        public IReadOnlyList<string> Subfolders(string asked) => Under(asked.Replace('\\', '/'));

        private IReadOnlyList<string> Under(string path) => [.. Folders.Where(f => f.StartsWith(path + "/", StringComparison.Ordinal) && f.IndexOf('/', path.Length + 1) < 0).Select(f => f[(path.Length + 1)..])];

        // The doctor runs the real dotnet host, whose file name ends in .exe on Windows; the scripted output is keyed by the bare program name.
        public string? Run(string program, params string[] arguments) => Output.GetValueOrDefault(Path.GetFileNameWithoutExtension(program) + " " + string.Join(' ', arguments));
    }

    private static DoctorCheck Find(List<DoctorCheck> checks, string name) => checks.Single(c => c.Name.Contains(name, StringComparison.Ordinal));

    [Fact]
    public void ABareLinuxMachineIsToldWhatToInstallForEachStep()
    {
        var checks = Doctor.Check(new Machine("linux"));

        Assert.False(Find(checks, ".NET SDK").Found);
        var clang = Find(checks, "linker driver");
        Assert.False(clang.Found);
        Assert.Equal("aot", clang.Needed);
        Assert.Contains("apt install clang", clang.Install, StringComparison.Ordinal);
        Assert.DoesNotContain(checks, c => c.Name.Contains("zlib", StringComparison.Ordinal));
        Assert.Contains("sdkmanager", Find(checks, "Android NDK").Install, StringComparison.Ordinal);
        Assert.Contains("workload install wasm-tools", Find(checks, "wasm-tools").Install, StringComparison.Ordinal);
        // A target the machine cannot build is reported, not hidden, and does not make a desktop build "not ready".
        Assert.False(Find(checks, "Android SDK").Required);
        Assert.All(checks.Where(c => c.Found), c => Assert.Null(c.Install));
    }

    [Fact]
    public void ALinuxMachineWithTheToolsHasNothingMissing()
    {
        var m = new Machine("linux");
        m.Environment["WAYLAND_DISPLAY"] = "wayland-0";
        m.Programs.UnionWith(["dotnet", "clang", "objcopy"]);
        m.Output["dotnet --version"] = "10.0.100\n";
        m.Output["dotnet workload list"] = "wasm-tools 10.0.100 SDK 10.0.100\n";

        var checks = Doctor.Check(m, "linux");

        Assert.DoesNotContain(checks, c => c is { Required: true, Found: false });
        Assert.True(Find(checks, "linker driver").Found);
        Assert.Contains("10.0.100", Find(checks, ".NET SDK").Detail, StringComparison.Ordinal);
        // --target keeps the asked target and what every target needs.
        Assert.All(checks, c => Assert.True(c.Target is "all" or "linux"));
    }

    [Fact]
    public void GccAloneLinksNativeAotAndNothingElseIsAskedFor()
    {
        // The state of a machine where `dotnet publish -r linux-x64` works: gcc and objcopy, no clang, no zlib.h.
        var m = new Machine("linux");
        m.Programs.UnionWith(["dotnet", "gcc", "objcopy"]);
        m.Output["dotnet --version"] = "10.0.100\n";

        var checks = Doctor.Check(m, "linux");

        Assert.True(Find(checks, "linker driver").Found);
        Assert.DoesNotContain(checks, c => c is { Required: true, Found: false, Needed: "aot" });
    }

    [Fact]
    public void AVersionedClangAloneIsNotWhatThePublishLooksFor()
    {
        var m = new Machine("linux");
        m.Programs.UnionWith(["dotnet", "clang-18", "objcopy"]);
        m.Output["dotnet --version"] = "10.0.100\n";

        var driver = Find(Doctor.Check(m, "linux"), "linker driver");

        Assert.False(driver.Found);
        Assert.Contains("clang-18", driver.Install, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOlderSdkDoesNotCount()
    {
        var m = new Machine("linux");
        m.Programs.Add("dotnet");
        m.Output["dotnet --version"] = "8.0.400";

        Assert.False(Find(Doctor.Check(m), ".NET SDK").Found);
    }

    [Fact]
    public void AndroidPiecesAreFoundInTheSdkFolder()
    {
        var m = new Machine("linux");
        m.Environment["ANDROID_HOME"] = "/sdk";
        m.Folders.UnionWith(["/sdk", "/sdk/build-tools", "/sdk/build-tools/36.0.0", "/sdk/platforms", "/sdk/platforms/android-36", "/sdk/ndk", "/sdk/ndk/27.2.12479018"]);
        m.Files.Add("/sdk/platform-tools/adb");

        var checks = Doctor.Check(m, "android");

        Assert.True(Find(checks, "build-tools").Found);
        Assert.True(Find(checks, "platform (android.jar)").Found);
        Assert.True(Find(checks, "Android NDK").Found);
        Assert.True(Find(checks, "adb").Found);
        Assert.False(Find(checks, "JDK").Found);
    }

    [Fact]
    public void WindowsNeedsTheCppBuildToolsForNativeAot()
    {
        var checks = Doctor.Check(new Machine("windows"), "windows");

        var msvc = Find(checks, "MSVC");
        Assert.False(msvc.Found);
        Assert.Contains("Desktop development with C++", msvc.Install, StringComparison.Ordinal);
    }

    [Fact]
    public void JsonNamesEveryCheckWithItsStatus()
    {
        var checks = Doctor.Check(new Machine("linux"), "browser");
        var json = JsonSerializer.Serialize(checks.Select(c => c.Name));

        Assert.Contains("wasm-tools", json, StringComparison.Ordinal);
        Assert.Contains(checks, c => c.Target == "all");
    }

    [Fact]
    public void PackagesGoToTheDistFolderBesideTheProjectUnlessAskedOtherwise()
    {
        var project = Path.Combine(Path.GetTempPath(), "app", "App.csproj");

        Assert.Equal(Path.Combine(Path.GetTempPath(), "app", "dist"), Packaging.Packager.OutputFolder(new CliArgs(["package", project]), project));
        var elsewhere = Path.Combine(Path.GetTempPath(), "out");
        Assert.Equal(elsewhere, Packaging.Packager.OutputFolder(new CliArgs(["package", project, "--output", elsewhere]), project));
    }

    [Fact]
    public void AnApkCarriesTheOnePhoneAbiAndABundleCarriesBoth()
    {
        Assert.Equal("arm64-v8a", Android.AndroidPackager.DefaultAbis(bundle: false));
        Assert.Equal("arm64-v8a,x86_64", Android.AndroidPackager.DefaultAbis(bundle: true));
    }
}
