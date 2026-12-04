using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace OneApp.HotReload;

/// <summary>What a reload build produced.</summary>
/// <param name="Succeeded">True when the build finished without errors.</param>
/// <param name="Diagnostics">Every distinct error and warning the build printed.</param>
/// <param name="Output">The build's whole output, for the log.</param>
internal sealed record BuildOutcome(bool Succeeded, IReadOnlyList<ReloadDiagnostic> Diagnostics, string Output);

/// <summary>Builds the app's project into a folder of its own, and emits the markup compiler's generated files beside it.</summary>
internal interface IReloadBuild
{
    /// <summary>Runs the build to completion; never throws for a failed build, only for a build that could not be started.</summary>
    /// <param name="project">The project file.</param>
    /// <param name="configuration">The configuration the app runs in.</param>
    /// <param name="outDir">Where the build's output goes; not the folder the running app was started from.</param>
    /// <param name="generatedDir">Where the compiler writes generated sources.</param>
    BuildOutcome Run(string project, string configuration, string outDir, string generatedDir);
}

/// <summary>The real build: <c>dotnet build</c> on the project.</summary>
internal sealed partial class DotnetBuild : IReloadBuild
{
    public BuildOutcome Run(string project, string configuration, string outDir, string generatedDir)
    {
        // The app was started from a restored project, so a save does not restore again; a project whose assets are missing is restored and built once more.
        var outcome = RunBuild(project, configuration, outDir, generatedDir, restore: false);
        if (!outcome.Succeeded && (outcome.Output.Contains("NETSDK1004", StringComparison.Ordinal) || outcome.Output.Contains("NETSDK1064", StringComparison.Ordinal) || outcome.Output.Contains("NETSDK1005", StringComparison.Ordinal)))
        {
            outcome = RunBuild(project, configuration, outDir, generatedDir, restore: true);
        }

        return outcome;
    }

    private static BuildOutcome RunBuild(string project, string configuration, string outDir, string generatedDir, bool restore)
    {
        var start = new ProcessStartInfo(FindDotnet())
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(project) ?? ".",
        };
        foreach (var a in new[]
        {
            "build", project, "-c", configuration, "-nologo", "-v:q", "-nodeReuse:false",
            "-p:OutDir=" + outDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
            "-p:EmitCompilerGeneratedFiles=true",
            "-p:CompilerGeneratedFilesOutputPath=" + generatedDir,
            // The markup compiler is a source generator and still checks every template and style sheet; what is skipped is the code
            // analyzers (style and quality rules), which only slow the loop down and cannot change what the UI shows.
            "-p:RunAnalyzersDuringBuild=false",
        })
        {
            start.ArgumentList.Add(a);
        }

        if (!restore)
        {
            start.ArgumentList.Add("--no-restore");
        }

        // The build must not itself try to hot reload or listen: it is a compiler run, not an app.
        start.Environment["ONEAPP_HARNESS"] = "0";
        start.Environment["ONEAPP_RELOAD"] = "0";
        var text = new StringBuilder();
        using var process = Process.Start(start) ?? throw new InvalidOperationException("dotnet could not be started.");
        void Add(string? line)
        {
            if (line is not null)
            {
                lock (text)
                {
                    text.AppendLine(line);
                }
            }
        }

        process.OutputDataReceived += (_, e) => Add(e.Data);
        process.ErrorDataReceived += (_, e) => Add(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(TimeSpan.FromMinutes(10)))
        {
            process.Kill(entireProcessTree: true);
            return new BuildOutcome(false, [new ReloadDiagnostic("error", "ONEAPP", "The build did not finish in 10 minutes.", null, 0, 0)], text.ToString());
        }

        process.WaitForExit();
        string output;
        lock (text)
        {
            output = text.ToString();
        }

        var diagnostics = Parse(output);
        var ok = process.ExitCode == 0 && !diagnostics.Any(d => d.Severity == "error");
        if (!ok && !diagnostics.Any(d => d.Severity == "error"))
        {
            diagnostics.Add(new ReloadDiagnostic("error", "ONEAPP", "The build failed with exit code " + process.ExitCode.ToString(CultureInfo.InvariantCulture) + ".", null, 0, 0));
        }

        return new BuildOutcome(ok, diagnostics, output);
    }

    // The dotnet that started this app (dotnet run and dotnet watch say so), else the one beside the runtime this app runs on, else the PATH's.
    internal static string FindDotnet()
    {
        var host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if (!string.IsNullOrEmpty(host) && File.Exists(host))
        {
            return host;
        }

        var name = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
        var beside = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", name));
        return File.Exists(beside) ? beside : name;
    }

    // MSBuild: "path(line,col): error ID: message [project]" and, for a message with no place, "MSBUILD : error ID: message".
    [GeneratedRegex(@"^(?<file>.*?)(?:\((?<line>\d+)(?:,(?<col>\d+))?(?:,\d+,\d+)?\))?\s*:\s*(?<sev>error|warning)\s+(?<id>[A-Za-z]+\d+)\s*:\s*(?<msg>.*?)(?:\s+\[[^\]]+\])?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static List<ReloadDiagnostic> Parse(string output)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<ReloadDiagnostic>();
        foreach (var raw in output.Split('\n'))
        {
            var m = Line().Match(raw.TrimEnd('\r'));
            if (!m.Success)
            {
                continue;
            }

            var file = m.Groups["file"].Value.Trim();
            var d = new ReloadDiagnostic(
                m.Groups["sev"].Value,
                m.Groups["id"].Value,
                m.Groups["msg"].Value,
                file.Length == 0 || file.Contains(" : ", StringComparison.Ordinal) || file.EndsWith("MSBUILD", StringComparison.Ordinal) ? null : file,
                m.Groups["line"].Success ? int.Parse(m.Groups["line"].Value, CultureInfo.InvariantCulture) : 0,
                m.Groups["col"].Success ? int.Parse(m.Groups["col"].Value, CultureInfo.InvariantCulture) : 0);
            if (seen.Add(d.Severity + d.Id + d.File + d.Line + d.Column + d.Message))
            {
                list.Add(d);
            }
        }

        return list;
    }
}

/// <summary>Reads the stylesheets the markup compiler generated (a <c>__Css()</c> method, or a <c>__Css</c> constant in older output), so a stylesheet edit can be applied without running the new code.</summary>
internal static partial class GeneratedStyles
{
    [GeneratedRegex("AddStyleSheet\\(\"(?<key>data-oui-[0-9a-f]+)\",\\s*__Css(?:\\(\\))?\\)", RegexOptions.CultureInvariant)]
    private static partial Regex Key();

    [GeneratedRegex("__Css(?:\\(\\))?\\s*(?:=>|=)\\s*\"(?<lit>(?:[^\"\\\\]|\\\\.)*)\";", RegexOptions.CultureInvariant)]
    private static partial Regex Literal();

    /// <summary>Scope key to scoped stylesheet text, for every <c>*.oui.g.cs</c> under <paramref name="dir"/>.</summary>
    public static Dictionary<string, string> Read(string dir)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(dir))
        {
            return result;
        }

        foreach (var file in Directory.EnumerateFiles(dir, "*.oui.g.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            if (Key().Match(text) is { Success: true } k && Literal().Match(text) is { Success: true } l && Unescape(l.Groups["lit"].Value) is { } css)
            {
                result[k.Groups["key"].Value] = css;
            }
        }

        return result;
    }

    // The compiler writes the sheet as a regular C# string literal (quote, backslash, \n \r \t \0 and \uXXXX); anything else means the file is not ours.
    internal static string? Unescape(string s)
    {
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\')
            {
                sb.Append(s[i]);
                continue;
            }

            if (++i >= s.Length)
            {
                return null;
            }

            switch (s[i])
            {
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case '0': sb.Append('\0'); break;
                case 'u':
                    if (i + 4 >= s.Length || !int.TryParse(s.AsSpan(i + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                    {
                        return null;
                    }

                    sb.Append((char)code);
                    i += 4;
                    break;
                default:
                    return null;
            }
        }

        return sb.ToString();
    }
}
