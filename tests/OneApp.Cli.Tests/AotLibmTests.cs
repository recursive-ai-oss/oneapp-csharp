using System.Diagnostics;

namespace OneApp.Cli.Tests;

/// <summary>
/// Publishes a NativeAOT app and checks that none of its libm imports were bound to a compatibility stub inside the app, which would make the
/// first call loop forever. Slow, so it runs only when ONEAPP_AOT_TESTS=1, on Linux x64 with the NativeAOT toolchain.
/// </summary>
public sealed class AotLibmTests
{
    [Fact]
    public void PublishedAppNeverBindsALibmImportToAStubInsideItself()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ONEAPP_AOT_TESTS") == "1", "set ONEAPP_AOT_TESTS=1 to publish a NativeAOT app");
        Assert.SkipUnless(OperatingSystem.IsLinux() && System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.X64, "the stubs are checked on Linux x64");

        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "OneApp.slnx")))
        {
            root = Path.GetDirectoryName(root);
        }

        Assert.NotNull(root);
        var output = Directory.CreateTempSubdirectory("oneapp-aot-libm").FullName;
        try
        {
            var publish = Run("dotnet", ["publish", Path.Combine(root, "samples", "Hello", "Hello.csproj"), "-c", "Release", "-r", "linux-x64", "-o", output, "-warnaserror", "-v", "q", "-clp:NoSummary"], root, 1200);
            Assert.True(publish.Exit == 0, publish.Output);

            var check = Run("sh", [Path.Combine(root, "tools", "aot-libm-check.sh"), output, "Hello"], root, 60);
            Assert.True(check.Exit == 0, check.Output);

            var run = Run(Path.Combine(output, "Hello"), ["--self-check"], root, 60);
            Assert.True(run.Exit == 0, run.Output);
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    private static (int Exit, string Output) Run(string file, string[] args, string cwd, int seconds)
    {
        var info = new ProcessStartInfo(file) { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args)
        {
            info.ArgumentList.Add(a);
        }

        using var p = Process.Start(info)!;
        var text = new System.Text.StringBuilder();
        p.OutputDataReceived += (_, e) => { lock (text) { text.AppendLine(e.Data); } };
        p.ErrorDataReceived += (_, e) => { lock (text) { text.AppendLine(e.Data); } };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        if (!p.WaitForExit(seconds * 1000))
        {
            p.Kill(entireProcessTree: true);
            return (-1, $"{file} did not finish in {seconds} s");
        }

        p.WaitForExit();
        lock (text) { return (p.ExitCode, text.ToString()); }
    }
}
