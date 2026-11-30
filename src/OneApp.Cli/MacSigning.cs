using System.Diagnostics;
using System.Text;

namespace OneApp.Cli;

/// <summary>
/// Seals a macOS application bundle and checks the seal. Used by <c>oneapp install</c> for the bundle and the disk image.
/// </summary>
/// <remarks>
/// <c>codesign</c> treats every file in <c>Contents/MacOS</c> as code that has to carry its own signature before the bundle can be sealed, not
/// only Mach-O files. A NativeAOT app has one file there. A self-contained managed app has hundreds of assemblies, so signing only the bundle
/// fails with "code object is not signed at all". The files are therefore signed first, then the bundle, then the result is verified with the
/// same strict, deep check Gatekeeper's tooling uses. The identity is a parameter: <c>-</c> (the default) is an ad-hoc signature that needs no
/// account; a Developer ID Application identity adds the hardened runtime and a secure timestamp, which notarization requires.
/// </remarks>
internal static class MacSigning
{
    private const string CodeSign = "/usr/bin/codesign";

    /// <summary>The identity that means "ad hoc": a signature made without a certificate.</summary>
    internal const string AdHoc = "-";

    /// <summary>The entitlements a hardened-runtime build of a managed (non-AOT) app needs, because the .NET runtime generates code and loads assemblies it did not sign.</summary>
    internal const string ManagedEntitlements = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
        	<key>com.apple.security.cs.allow-jit</key>
        	<true/>
        	<key>com.apple.security.cs.allow-unsigned-executable-memory</key>
        	<true/>
        	<key>com.apple.security.cs.disable-library-validation</key>
        	<true/>
        </dict>
        </plist>

        """;

    /// <summary>The arguments that follow <c>--force --sign IDENTITY</c> for <paramref name="identity"/>.</summary>
    internal static List<string> IdentityOptions(string identity, string? entitlements)
    {
        var options = new List<string>();
        if (identity != AdHoc)
        {
            // Notarization rejects a signature without the hardened runtime and a secure timestamp.
            options.AddRange(["--options", "runtime", "--timestamp"]);
        }

        if (entitlements is not null)
        {
            options.AddRange(["--entitlements", entitlements]);
        }

        return options;
    }

    /// <summary>
    /// Signs everything in the bundle's program folder except the main executable, then the bundle, then verifies it.
    /// </summary>
    /// <param name="bundle">The <c>.app</c> folder.</param>
    /// <param name="executable">The bundle's main executable, signed as part of the bundle.</param>
    /// <param name="identity">A <c>codesign</c> identity, or <see cref="AdHoc"/>.</param>
    /// <param name="entitlements">An entitlements file for the bundle's main executable, or null.</param>
    internal static async Task SealAsync(string bundle, string executable, string identity, string? entitlements)
    {
        var macos = Path.Combine(bundle, "Contents", "MacOS");
        var main = Path.GetFullPath(executable);
        var files = Directory.EnumerateFiles(macos, "*", SearchOption.AllDirectories)
            .Where(f => !string.Equals(Path.GetFullPath(f), main, StringComparison.Ordinal) && !IsLink(f))
            .Order(StringComparer.Ordinal)
            .ToList();

        // Hundreds of small files: sign them in batches, a few batches at a time, instead of one process each.
        var options = IdentityOptions(identity, entitlements: null);
        var batches = files.Chunk(40).ToList();
        using var gate = new SemaphoreSlim(Math.Max(1, Math.Min(4, Environment.ProcessorCount)));
        var results = await Task.WhenAll(batches.Select(async batch =>
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Installer.RunAsync(CodeSign, ["--force", "--sign", identity, .. options, .. batch]).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        })).ConfigureAwait(false);
        if (results.Any(c => c != 0))
        {
            throw new CliException("sign_failed", $"codesign could not sign the files in {macos} (exit code {results.First(c => c != 0)}).", 1);
        }

        var sealCode = await Installer.RunAsync(CodeSign, ["--force", "--sign", identity, .. IdentityOptions(identity, entitlements), bundle]).ConfigureAwait(false);
        if (sealCode != 0)
        {
            throw new CliException("sign_failed", $"codesign could not seal the bundle (exit code {sealCode}).", 1);
        }

        await VerifyAsync(bundle).ConfigureAwait(false);
    }

    /// <summary>Runs <c>codesign --verify --deep --strict</c> and throws with its message when the bundle does not pass.</summary>
    internal static async Task VerifyAsync(string bundle)
    {
        var (code, output) = await Capture(CodeSign, ["--verify", "--deep", "--strict", bundle]).ConfigureAwait(false);
        if (code != 0)
        {
            throw new CliException("sign_failed", $"The sealed bundle does not verify: {output.Trim()}", 1);
        }
    }

    /// <summary>Signs a disk image; a disk image is signed as a whole file and holds no nested code.</summary>
    internal static async Task SignImageAsync(string dmg, string identity)
    {
        var code = await Installer.RunAsync(CodeSign, ["--force", "--sign", identity, .. IdentityOptions(identity, null), dmg]).ConfigureAwait(false);
        if (code != 0)
        {
            throw new CliException("sign_failed", $"codesign could not sign the disk image (exit code {code}).", 1);
        }
    }

    private static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null;

    private static async Task<(int Code, string Output)> Capture(string program, List<string> arguments)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in arguments)
        {
            start.ArgumentList.Add(a);
        }

        using var process = Process.Start(start) ?? throw new CliException("launch_failed", program + " could not be started.");
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync().ConfigureAwait(false);
        return (process.ExitCode, new StringBuilder().Append(await output.ConfigureAwait(false)).Append(await error.ConfigureAwait(false)).ToString());
    }
}
