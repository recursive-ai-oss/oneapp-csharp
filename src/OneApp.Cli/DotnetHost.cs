using System.Runtime.InteropServices;

namespace OneApp.Cli;

/// <summary>
/// Finds the <c>dotnet</c> program the tool starts for <c>publish</c>, <c>run</c> and property evaluation, so a shell without it on <c>PATH</c>
/// still works when .NET is installed in one of the usual places, and says exactly what is missing when it is not.
/// </summary>
internal static class DotnetHost
{
    private static string? _cached;

    /// <summary>The full path of <c>dotnet</c>, or a <see cref="CliException"/> naming the places that were searched.</summary>
    public static string Path() => Locate is { } locate ? locate() : _cached ??= Default();

    /// <summary>Replaces the search, so a test can show what the tool does when no .NET is installed.</summary>
    internal static Func<string>? Locate { get; set; }

    private static string Default() => Find(
        Environment.GetEnvironmentVariable,
        Environment.GetEnvironmentVariable("PATH"),
        RuntimeEnvironment.GetRuntimeDirectory(),
        File.Exists,
        OperatingSystem.IsWindows());

    /// <summary>The environment variable the .NET host reads for this process architecture, such as <c>DOTNET_ROOT_X64</c>.</summary>
    internal static string ArchitectureVariable() => "DOTNET_ROOT_" + RuntimeInformation.ProcessArchitecture.ToString().ToUpperInvariant();

    /// <summary>The search itself, with the environment and the file system passed in so a test can steer it.</summary>
    internal static string Find(Func<string, string?> env, string? path, string runtimeDirectory, Func<string, bool> exists, bool windows)
    {
        var file = windows ? "dotnet.exe" : "dotnet";
        var tried = new List<string>();

        string? Probe(string? folder)
        {
            if (string.IsNullOrEmpty(folder))
            {
                return null;
            }

            var candidate = System.IO.Path.Combine(folder, file);
            tried.Add(folder);
            return exists(candidate) ? candidate : null;
        }

        // DOTNET_ROOT is the documented way to say where .NET is; the PATH comes next, then the folder this tool itself is running from
        // (<root>/shared/Microsoft.NETCore.App/<version>/), then the install folders the Microsoft installers and scripts use.
        // The architecture-specific variable wins over the plain one, as it does for the .NET host.
        var found = Probe(env(ArchitectureVariable())) ?? Probe(env("DOTNET_ROOT"));
        if (found is null && !string.IsNullOrEmpty(path))
        {
            foreach (var folder in path.Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                if ((found = Probe(folder.Trim('"'))) is not null)
                {
                    break;
                }
            }
        }

        if (found is null && !string.IsNullOrEmpty(runtimeDirectory))
        {
            var root = System.IO.Path.GetFullPath(System.IO.Path.Combine(runtimeDirectory, "..", "..", ".."));
            found = Probe(root);
        }

        if (found is null)
        {
            var home = env(windows ? "USERPROFILE" : "HOME");
            var folders = new List<string>();
            if (!string.IsNullOrEmpty(home))
            {
                folders.Add(System.IO.Path.Combine(home, ".dotnet"));
            }

            if (windows)
            {
                folders.Add(System.IO.Path.Combine(env("ProgramFiles") ?? @"C:\Program Files", "dotnet"));
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                folders.AddRange(["/usr/local/share/dotnet", "/opt/homebrew/opt/dotnet/libexec", "/opt/homebrew/share/dotnet"]);
            }
            else
            {
                folders.AddRange(["/usr/share/dotnet", "/usr/lib/dotnet", "/usr/lib64/dotnet", "/opt/dotnet", "/usr/local/share/dotnet"]);
            }

            foreach (var folder in folders)
            {
                if ((found = Probe(folder)) is not null)
                {
                    break;
                }
            }
        }

        return found ?? throw new CliException(
            "dotnet_missing",
            $"oneapp needs the .NET SDK to publish and run an app, and could not find '{file}' in DOTNET_ROOT or {ArchitectureVariable()}, on PATH or in the usual install folders ({string.Join(", ", tried.Distinct(StringComparer.Ordinal))}). Install the SDK from https://dotnet.microsoft.com/download, or set DOTNET_ROOT to the folder that holds {file}.",
            1);
    }
}
