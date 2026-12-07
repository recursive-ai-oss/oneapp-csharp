using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace OneApp.Cli;

/// <summary>Starts an app with <c>dotnet run</c> in the Debug configuration and its listener on, and reports where it listens.</summary>
internal static class Launcher
{
    public static async Task<int> RunAsync(CliArgs args)
    {
        if (args.Flag("android"))
        {
            return await Android.AndroidCommands.RunAsync(args).ConfigureAwait(false);
        }

        var target = args.Word(1, "project file or folder");
        if (!File.Exists(target) && !Directory.Exists(target))
        {
            throw new CliException("usage", $"'{target}' is not a project file or a folder.", 2);
        }

        var timeout = TimeSpan.FromSeconds(args.Int("timeout") ?? 300);
        var id = Guid.NewGuid().ToString("N");
        var dir = AppEndpoint.PrivateDirectory();
        var info = Path.Combine(dir, id + ".json");
        var log = Path.Combine(dir, id + ".log");
        var detach = args.Flag("detach");

        // Debug on purpose: Release builds contain no listener.
        var command = new List<string> { DotnetHost.Path(), "run", "--project", Path.GetFullPath(target), "-c", "Debug", "--no-launch-profile" };
        if (args.Rest.Length > 0)
        {
            command.Add("--");
            command.AddRange(args.Rest);
        }

        var environment = new List<KeyValuePair<string, string>>
        {
            new("ONEAPP_HARNESS", args.Flag("tcp") ? "tcp:0" : "unix:auto"),
            new("ONEAPP_HARNESS_INFO", info),
        };
        if (args.Flag("headless"))
        {
            environment.Add(new("ONEAPP_BACKEND", "headless"));
        }

        var start = detach ? Detached(command, log, environment) : Attached(command);
        if (!start.UseShellExecute)
        {
            foreach (var (key, value) in environment)
            {
                start.Environment[key] = value;
            }
        }

        using var process = Process.Start(start) ?? throw new CliException("launch_failed", "dotnet could not be started.");
        if (!detach)
        {
            process.OutputDataReceived += (_, e) => Console.Error.WriteLine(e.Data);
            process.ErrorDataReceived += (_, e) => Console.Error.WriteLine(e.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        var clock = Stopwatch.StartNew();
        while (!File.Exists(info))
        {
            if (process.HasExited)
            {
                throw new CliException("app_exited", $"The app exited with code {process.ExitCode} before it listened." + (detach ? $" Output: {log}" : string.Empty), 1);
            }

            if (clock.Elapsed > timeout)
            {
                throw new CliException("timeout", $"The app did not start listening within {timeout.TotalSeconds:0} s." + (detach ? $" Output: {log}" : string.Empty), 1);
            }

            await Task.Delay(100).ConfigureAwait(false);
        }

        var endpoint = AppEndpoint.ReadInfo(info);
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteNumber("pid", endpoint.Pid);
            w.WriteNumber("launcherPid", process.Id);
            w.WriteString("address", endpoint.Address);
            w.WriteString("info", info);
            if (detach)
            {
                w.WriteString("log", log);
            }

            w.WriteEndObject();
        }

        Console.Out.WriteLine(Encoding.UTF8.GetString(ms.ToArray()));
        if (detach)
        {
            return 0;
        }

        await process.WaitForExitAsync().ConfigureAwait(false);
        var exit = process.ExitCode;

        // After a hot reload that needed a rebuild the app starts its replacement itself and quits, leaving a marker beside the discovery file.
        // Stay until the replacement ends too, so the terminal keeps showing the app's output and Ctrl+C still means "stop".
        var marker = info + ".restart";
        for (var pid = endpoint.Pid; File.Exists(marker); )
        {
            File.Delete(marker);
            var handover = Stopwatch.StartNew();
            var next = pid;
            while (next == pid && handover.Elapsed < TimeSpan.FromSeconds(60))
            {
                await Task.Delay(100).ConfigureAwait(false);
                try
                {
                    next = File.Exists(info) ? AppEndpoint.ReadInfo(info).Pid : pid;
                }
                catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
                {
                    // The replacement is writing the file.
                }
            }

            if (next == pid)
            {
                return exit;
            }

            pid = next;
            try
            {
                using var successor = Process.GetProcessById(pid);
                await successor.WaitForExitAsync().ConfigureAwait(false);
            }
            catch (ArgumentException)
            {
                return exit;
            }
        }

        return exit;
    }

    private static ProcessStartInfo Attached(List<string> command)
    {
        var start = new ProcessStartInfo(command[0]) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in command.Skip(1))
        {
            start.ArgumentList.Add(a);
        }

        return start;
    }

    // Detached, the app's output goes to a file, so nothing is left waiting on a pipe this process is about to close.
    private static ProcessStartInfo Detached(List<string> command, string log, List<KeyValuePair<string, string>> environment)
    {
        if (OperatingSystem.IsWindows())
        {
            // Two things a plain start gets wrong here. cmd.exe does not read the backslash-escaped quotes that ArgumentList would put around one
            // long argument, so the program never started (exit code 1, no output file): one raw command line with /s, which strips exactly the
            // outer pair of quotes, is read as written. And a started process inherits this one's standard handles, so a caller that reads our
            // output through a pipe (`app=$(oneapp run . --detach | jq ...)`) would wait until the app quit; the shell's own start does not pass
            // them on. It cannot carry an environment block, so the variables are set in the command line.
            var sets = string.Concat(environment.Select(e => "set \"" + e.Key + "=" + e.Value + "\"&& "));
            return new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                Arguments = "/s /c \"" + sets + string.Join(' ', command.Select(Quote)) + " > " + Quote(log) + " 2>&1\"",
            };
        }

        var sh = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        sh.ArgumentList.Add("-c");
        sh.ArgumentList.Add("exec " + string.Join(' ', command.Select(Quote)) + " > " + Quote(log) + " 2>&1 < /dev/null");
        return sh;
    }

    private static string Quote(string s) =>
        OperatingSystem.IsWindows() ? "\"" + s.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"" : "'" + s.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}
