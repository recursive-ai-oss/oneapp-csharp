using System.Diagnostics;
using System.Text;
using System.Text.Json;
using OneApp.Cli.Packaging;

namespace OneApp.Cli;

/// <summary>
/// Signs a package through Microsoft's cloud code-signing service. Microsoft documents one route: <c>signtool</c> with the service's client
/// library (<c>Azure.CodeSigning.Dlib.dll</c>) and a small metadata file naming the endpoint, account and certificate profile. The developer
/// installs both (the Windows SDK and the service's client tools) and signs in the way the service documents, for example with
/// <c>az login</c> or the <c>AZURE_*</c> environment variables; this tool only runs <c>signtool</c> as a process.
/// </summary>
/// <remarks>
/// The certificate stays in the service, so its subject is not known here: the package's publisher has to be passed (<c>--publisher</c> or
/// <c>OneAppPublisher</c>) and equal the profile's subject, which the service reports when signing fails.
/// </remarks>
internal static class CloudSigner
{
    /// <summary>The timestamp service Microsoft documents for its signing service, used when none is configured.</summary>
    internal const string DefaultTimestampUrl = "http://timestamp.acs.microsoft.com";

    /// <summary>The metadata file the client library reads.</summary>
    internal static string MetadataJson(CloudSigningSettings cloud)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteString("Endpoint", cloud.Endpoint);
            w.WriteString("CodeSigningAccountName", cloud.Account);
            w.WriteString("CertificateProfileName", cloud.Profile);
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>The <c>signtool sign</c> arguments for a package.</summary>
    internal static List<string> SigntoolArguments(string file, string dlib, string metadataFile, string timestampUrl) =>
        ["sign", "/fd", "SHA256", "/tr", timestampUrl, "/td", "SHA256", "/dlib", dlib, "/dmdf", metadataFile, file];

    /// <summary>Finds <c>signtool.exe</c>: the configured path, the Windows SDK's newest, then the <c>PATH</c>.</summary>
    /// <exception cref="CliException"><c>cloud_sign_unavailable</c> off Windows, <c>signtool_missing</c> when it is not found.</exception>
    internal static string FindSigntool(CloudSigningSettings cloud, Func<string, string?>? env = null, Func<string, bool>? exists = null, Func<string, IEnumerable<string>>? list = null)
    {
        env ??= Environment.GetEnvironmentVariable;
        exists ??= File.Exists;
        list ??= d => Directory.Exists(d) ? Directory.GetDirectories(d) : [];
        if (cloud.Signtool is { } configured)
        {
            return exists(configured) ? configured : throw new CliException("signtool_missing", $"signtool was configured as '{configured}', which does not exist.", 2);
        }

        var sdk = Path.Combine(env("ProgramFiles(x86)") ?? @"C:\Program Files (x86)", "Windows Kits", "10", "bin");
        foreach (var version in list(sdk).OrderByDescending(v => Path.GetFileName(v), StringComparer.OrdinalIgnoreCase))
        {
            var candidate = Path.Combine(version, "x64", "signtool.exe");
            if (exists(candidate))
            {
                return candidate;
            }
        }

        foreach (var dir in (env("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir, "signtool.exe");
            if (exists(candidate))
            {
                return candidate;
            }
        }

        throw new CliException("signtool_missing", "signtool.exe was not found. Install the Windows SDK (signtool 10.0.2261 or newer, which the cloud signing service needs), or set ONEAPP_SIGNTOOL to its path.", 2);
    }

    /// <summary>Finds the service's client library: the configured path, or where Microsoft's client tools install it.</summary>
    /// <exception cref="CliException"><c>cloud_dlib_missing</c>.</exception>
    internal static string FindDlib(CloudSigningSettings cloud, Func<string, string?>? env = null, Func<string, bool>? exists = null)
    {
        env ??= Environment.GetEnvironmentVariable;
        exists ??= File.Exists;
        if (cloud.Dlib is { } configured)
        {
            return exists(configured) ? configured : throw new CliException("cloud_dlib_missing", $"The cloud signing client library was configured as '{configured}', which does not exist.", 2);
        }

        var local = env("LOCALAPPDATA");
        if (local is not null)
        {
            foreach (var folder in new[] { "MicrosoftArtifactSigningClientTools", "MicrosoftTrustedSigningClientTools" })
            {
                var candidate = Path.Combine(local, "Microsoft", folder, "Azure.CodeSigning.Dlib.dll");
                if (exists(candidate))
                {
                    return candidate;
                }
            }
        }

        throw new CliException("cloud_dlib_missing", "Azure.CodeSigning.Dlib.dll, the cloud signing service's client library, was not found. Install Microsoft's client tools (winget install -e --id Microsoft.Azure.ArtifactSigningClientTools), or set ONEAPP_CLOUD_SIGN_DLIB to the DLL's path.", 2);
    }

    /// <summary>Signs <paramref name="file"/> in place.</summary>
    /// <exception cref="CliException"><c>cloud_sign_unavailable</c>, <c>signtool_missing</c>, <c>cloud_dlib_missing</c>, <c>cloud_sign_failed</c> with signtool's message.</exception>
    internal static async Task SignAsync(string file, WindowsSigningSettings settings, Notarization.Runner? run = null)
    {
        var cloud = settings.Cloud!;
        if (run is null && !OperatingSystem.IsWindows())
        {
            throw new CliException("cloud_sign_unavailable", "Cloud signing runs Microsoft's signtool, which exists on Windows only; package on Windows, or sign with a .pfx (--cert).", 2);
        }

        var signtool = FindSigntool(cloud);
        var dlib = FindDlib(cloud);
        var metadata = Path.Combine(Path.GetTempPath(), "oneapp-cloudsign-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllTextAsync(metadata, MetadataJson(cloud), new UTF8Encoding(false)).ConfigureAwait(false);
        try
        {
            var (code, output) = await (run ?? RunProcess)(signtool, SigntoolArguments(file, dlib, metadata, settings.TimestampUrl ?? DefaultTimestampUrl)).ConfigureAwait(false);
            if (code != 0)
            {
                var text = output.Trim();
                throw new CliException("cloud_sign_failed", $"signtool could not sign '{Path.GetFileName(file)}' (exit code {code}): {(text.Length <= 1500 ? text : "…" + text[^1500..])} Check that you are signed in to the service (az login, or the AZURE_* variables) and that the package publisher equals the certificate profile's subject.", 1);
            }
        }
        finally
        {
            File.Delete(metadata);
        }
    }

    private static async Task<(int Code, string Output)> RunProcess(string program, IReadOnlyList<string> arguments)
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
        return (process.ExitCode, await output.ConfigureAwait(false) + await error.ConfigureAwait(false));
    }
}
