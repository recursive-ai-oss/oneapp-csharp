using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace OneApp.Cli;

/// <summary>
/// Notarizes a macOS disk image or app bundle with Apple's notary service through the system's own <c>xcrun notarytool</c>, waits for the
/// verdict, and staples the ticket with <c>xcrun stapler</c> so the app opens offline without a Gatekeeper warning.
/// </summary>
internal static class Notarization
{
    private const string Xcrun = "/usr/bin/xcrun";

    /// <summary>Runs a program and returns its exit code and combined output; replaced in tests.</summary>
    internal delegate Task<(int Code, string Output)> Runner(string program, IReadOnlyList<string> arguments);

    /// <summary>The <c>notarytool submit</c> command line: waits for the verdict and prints it as JSON.</summary>
    internal static List<string> SubmitArguments(string file, NotarySettings notary) =>
        ["notarytool", "submit", file, "--key", notary.KeyFile, "--key-id", notary.KeyId, "--issuer", notary.IssuerId, "--wait", "--output-format", "json"];

    /// <summary>The <c>notarytool log</c> command line, for the reason a submission was rejected.</summary>
    internal static List<string> LogArguments(string submissionId, NotarySettings notary) =>
        ["notarytool", "log", submissionId, "--key", notary.KeyFile, "--key-id", notary.KeyId, "--issuer", notary.IssuerId];

    /// <summary>The <c>stapler staple</c> command line.</summary>
    internal static List<string> StapleArguments(string file) => ["stapler", "staple", file];

    /// <summary>Reads <c>notarytool</c>'s JSON verdict; the id and status are empty when the output is not that JSON.</summary>
    internal static (string Id, string Status) ParseVerdict(string output)
    {
        var start = output.IndexOf('{', StringComparison.Ordinal);
        var end = output.LastIndexOf('}');
        if (start < 0 || end < start)
        {
            return ("", "");
        }

        try
        {
            using var doc = JsonDocument.Parse(output[start..(end + 1)]);
            string Get(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            return (Get("id"), Get("status"));
        }
        catch (JsonException)
        {
            return ("", "");
        }
    }

    /// <summary>
    /// Submits <paramref name="submission"/> (a .dmg, .zip or .pkg) and staples every file in <paramref name="staple"/> once Apple accepts it.
    /// A disk image's ticket covers the app inside it, so the app is stapled from the same submission.
    /// </summary>
    /// <exception cref="CliException"><c>notarize_failed</c> when the tool cannot run or reports an error, <c>notarize_rejected</c> when Apple rejects the upload (the message carries the submission id and Apple's log), <c>staple_failed</c> when the ticket cannot be attached.</exception>
    internal static async Task RunAsync(string submission, IReadOnlyList<string> staple, NotarySettings notary, Runner? run = null)
    {
        run ??= RunProcess;
        var (code, output) = await run(Xcrun, SubmitArguments(submission, notary)).ConfigureAwait(false);
        var (id, status) = ParseVerdict(output);
        if (code != 0 && status.Length == 0)
        {
            throw new CliException("notarize_failed", $"notarytool could not submit '{Path.GetFileName(submission)}' (exit code {code}): {Tail(output)}", 1);
        }

        if (!string.Equals(status, "Accepted", StringComparison.OrdinalIgnoreCase))
        {
            var detail = "";
            if (id.Length > 0)
            {
                var (_, log) = await run(Xcrun, LogArguments(id, notary)).ConfigureAwait(false);
                detail = " Apple's log: " + Tail(log);
            }

            throw new CliException("notarize_rejected", $"Apple did not accept '{Path.GetFileName(submission)}' (status '{status}', submission id '{id}').{detail}", 1);
        }

        foreach (var file in staple)
        {
            var (stapled, text) = await run(Xcrun, StapleArguments(file)).ConfigureAwait(false);
            if (stapled != 0)
            {
                throw new CliException("staple_failed", $"stapler could not attach the ticket to '{file}' (exit code {stapled}): {Tail(text)}", 1);
            }
        }
    }

    private static string Tail(string text)
    {
        var t = text.Trim();
        return t.Length <= 1500 ? t : "…" + t[^1500..];
    }

    private static async Task<(int Code, string Output)> RunProcess(string program, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in arguments)
        {
            start.ArgumentList.Add(a);
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new CliException("launch_failed", program + " could not be started.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new CliException("notarize_failed", $"{program} could not be started ({ex.Message}); notarization needs Xcode or the Command Line Tools.", 1);
        }

        using (process)
        {
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync().ConfigureAwait(false);
            return (process.ExitCode, new StringBuilder().Append(await output.ConfigureAwait(false)).Append(await error.ConfigureAwait(false)).ToString());
        }
    }
}
