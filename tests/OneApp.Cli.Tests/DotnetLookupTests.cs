using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OneApp.Cli.Tests;

/// <summary>The tool finds .NET without it being on PATH, and says what to do when there is none.</summary>
[Collection("Console output")]
public sealed class DotnetLookupTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-lookup-tests").FullName;

    public void Dispose()
    {
        DotnetHost.Locate = null;
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void TheArchitectureSpecificRootWinsOverDotnetRoot()
    {
        var specific = DotnetHost.ArchitectureVariable();
        Assert.StartsWith("DOTNET_ROOT_", specific, StringComparison.Ordinal);
        var found = DotnetHost.Find(
            k => k == specific ? "/opt/arch" : k == "DOTNET_ROOT" ? "/opt/plain" : null,
            "",
            "",
            p => p == Path.Combine("/opt/arch", "dotnet") || p == Path.Combine("/opt/plain", "dotnet"),
            windows: false);
        Assert.Equal(Path.Combine("/opt/arch", "dotnet"), found);
    }

    [Fact]
    public void TheMessageNamesTheVariablesAndTheFolders()
    {
        var ex = Assert.Throws<CliException>(() => DotnetHost.Find(k => k == "DOTNET_ROOT" ? "/nowhere" : null, "/usr/bin", "", _ => false, windows: false));
        Assert.Contains(DotnetHost.ArchitectureVariable(), ex.Message, StringComparison.Ordinal);
        Assert.Contains("/nowhere", ex.Message, StringComparison.Ordinal);
        Assert.Contains("https://dotnet.microsoft.com/download", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithNoDotnetAnywhereRunExitsOneWithATypedErrorNotACrash()
    {
        DotnetHost.Locate = () => DotnetHost.Find(_ => null, "", "", _ => false, windows: false);
        var old = Console.Out;
        var output = new StringWriter();
        Console.SetOut(output);
        int exit;
        try
        {
            exit = await Program.Main(["run", _dir]);
        }
        finally
        {
            Console.SetOut(old);
        }

        Assert.Equal(1, exit);
        Assert.Contains("\"code\":\"dotnet_missing\"", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("DOTNET_ROOT", output.ToString(), StringComparison.Ordinal);
    }

    // A real tool process with an empty PATH: the only way to .NET is DOTNET_ROOT, whose 'dotnet' here is a script that records it was started.
    [Fact]
    public void AToolStartedWithAnEmptyPathStartsDotnetFromDotnetRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var root = Directory.CreateDirectory(Path.Combine(_dir, "sdk")).FullName;
        var marker = Path.Combine(_dir, "started.txt");
        var script = Path.Combine(root, "dotnet");
        File.WriteAllText(script, $"#!/bin/sh\necho \"$@\" > '{marker}'\nexit 3\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var project = Directory.CreateDirectory(Path.Combine(_dir, "app")).FullName;

        var tool = Path.Combine(AppContext.BaseDirectory, "oneapp.dll");
        var host = Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet");
        var start = new ProcessStartInfo(Path.GetFullPath(host)) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add(tool);
        start.ArgumentList.Add("run");
        start.ArgumentList.Add(project);
        start.ArgumentList.Add("--timeout");
        start.ArgumentList.Add("20");
        start.Environment["PATH"] = string.Empty;
        // The SDK starts test hosts with DOTNET_ROOT_<ARCH> set, and that variable wins over DOTNET_ROOT, as it does for the .NET host.
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("DOTNET_ROOT_", StringComparison.Ordinal)).ToList())
        {
            start.Environment.Remove(key);
        }

        start.Environment["DOTNET_ROOT"] = root;
        start.Environment["TMPDIR"] = _dir;
        start.Environment["HOME"] = _dir;
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        Assert.True(File.Exists(marker), "the dotnet from DOTNET_ROOT was never started: " + output);
        Assert.Contains("run --project", File.ReadAllText(marker), StringComparison.Ordinal);
        Assert.Contains("\"code\":\"app_exited\"", output, StringComparison.Ordinal);
        Assert.Contains("code 3", output, StringComparison.Ordinal);
    }
}
