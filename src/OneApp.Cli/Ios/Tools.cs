using System.Diagnostics;
using System.Text;

namespace OneApp.Cli.Ios;

/// <summary>Runs the Apple command line tools (<c>xcrun</c>, <c>codesign</c>, <c>security</c>, <c>sips</c>) the iOS commands rely on.</summary>
internal static class Tools
{
    /// <summary>Runs a program to the end and returns its exit code, standard output and standard error.</summary>
    public static async Task<(int Code, string Output, string Error)> RunAsync(string program, IEnumerable<string> arguments, string? workingDirectory = null, TimeSpan? timeout = null)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
        if (workingDirectory is not null)
        {
            start.WorkingDirectory = workingDirectory;
        }

        foreach (var a in arguments)
        {
            start.ArgumentList.Add(a);
        }

        try
        {
            using var process = Process.Start(start) ?? throw new CliException("launch_failed", program + " could not be started.", 1);
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            using var limit = new CancellationTokenSource(timeout ?? Timeout.InfiniteTimeSpan);
            try
            {
                await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Only the process this call started is stopped.
                process.Kill(entireProcessTree: true);
                return (-1, "", $"{program} did not finish within {timeout!.Value.TotalSeconds:0} seconds");
            }

            return (process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new CliException("tool_missing", $"{program} was not found ({ex.Message}). The iOS commands need a Mac with Xcode: xcode-select -s /Applications/Xcode.app/Contents/Developer.", 1);
        }
    }

    /// <summary>Runs a program and throws a typed error with its output when it fails.</summary>
    public static async Task<string> RunCheckedAsync(string code, string program, IEnumerable<string> arguments, string? workingDirectory = null)
    {
        var args = arguments.ToList();
        var (exit, output, error) = await RunAsync(program, args, workingDirectory).ConfigureAwait(false);
        if (exit != 0)
        {
            var text = (error + "\n" + output).Trim();
            throw new CliException(code, $"{program} {string.Join(' ', args.Take(3))} failed with exit code {exit}: {(text.Length > 1200 ? text[^1200..] : text)}", 1);
        }

        return output;
    }
}
