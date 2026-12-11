using System.Text;

namespace OneApp.Harness;

/// <summary>
/// Where the harness keeps its sockets and discovery files, shared by the app side and the <c>oneapp</c> tool (the tool project compiles this
/// file too, so both sides always agree). The folder is <c>oneapp-harness-USER</c>, mode 0700, under the temp folder when a socket path inside
/// it fits the operating system's limit for a Unix socket address, and under <c>/tmp</c> when it does not.
/// </summary>
/// <remarks>
/// A Unix socket address is a fixed-size field: <c>sun_path</c> holds 104 bytes on macOS (103 characters and the terminating zero) and 108 on
/// Linux. macOS gives every user a temp folder such as <c>/var/folders/xx/yyyy…/T/</c> that is already about 50 characters, so a folder name
/// with the user name and a file name overflows it. Instead of shortening names and hoping, the folder is chosen by measuring the longest path
/// that will be bound in it, using the smaller of the two limits so that a path that works on one system works on the other.
/// </remarks>
internal static class HarnessDirectory
{
    /// <summary>The most bytes (UTF-8) a socket path may have: the macOS limit, which is the smaller one.</summary>
    internal const int MaxSocketPathBytes = 103;

    // "<pid>-<n>.sock" with a pid of up to 10 digits and a number of up to 4, and the separator before it.
    private const int LongestFileName = 1 + 10 + 5 + 5;

    /// <summary>Candidate parent folders, best first: the temp folder (it follows <c>TMPDIR</c>), then <c>/tmp</c>.</summary>
    internal static IEnumerable<string> Parents()
    {
        yield return Path.GetTempPath();
        if (!OperatingSystem.IsWindows())
        {
            yield return "/tmp";
        }
    }

    /// <summary>Picks the folder path (it is not created) for <paramref name="user"/> under the first parent in which every socket path fits.</summary>
    internal static string Choose(string user, IEnumerable<string> parents)
    {
        string? first = null;
        foreach (var parent in parents)
        {
            var dir = Path.Combine(parent, "oneapp-harness-" + user);
            first ??= dir;
            if (Fits(dir))
            {
                return dir;
            }
        }

        // A user name so long that even /tmp overflows: keep a recognisable prefix and add a short hash so two such users still differ.
        var fallback = Path.Combine("/tmp", "oneapp-h-" + Hash(user));
        return OperatingSystem.IsWindows() ? first! : fallback;
    }

    /// <summary>The folder for the current user, created with mode 0700 when it does not exist.</summary>
    internal static string Resolve()
    {
        var dir = Choose(Environment.UserName, Parents());
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(dir);
            return dir;
        }

        // Anyone can create a folder with this name in a shared temp folder first, so a folder that is not ours alone is refused.
        Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var mode = File.GetUnixFileMode(dir);
        if ((mode & ~(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)) != 0)
        {
            throw new IOException($"'{dir}' is readable by others; remove it so the harness can make a private one.");
        }

        return dir;
    }

    /// <summary>Every folder an app might have used, for finding running apps: the chosen one first, then the other candidates that exist.</summary>
    internal static IEnumerable<string> Existing()
    {
        var chosen = Choose(Environment.UserName, Parents());
        yield return chosen;
        foreach (var parent in Parents())
        {
            var dir = Path.Combine(parent, "oneapp-harness-" + Environment.UserName);
            if (!string.Equals(dir, chosen, StringComparison.Ordinal) && Directory.Exists(dir))
            {
                yield return dir;
            }
        }
    }

    /// <summary>Throws <see cref="IOException"/> with a message that says what to do when <paramref name="path"/> is too long for a Unix socket.</summary>
    internal static void CheckSocketPath(string path)
    {
        var bytes = Encoding.UTF8.GetByteCount(path);
        if (bytes > MaxSocketPathBytes)
        {
            throw new IOException($"The socket path '{path}' is {bytes} bytes; a Unix socket address holds at most {MaxSocketPathBytes} on macOS. Use a shorter path, or unix:auto to let the harness choose one.");
        }
    }

    private static bool Fits(string dir) => Encoding.UTF8.GetByteCount(dir) + LongestFileName <= MaxSocketPathBytes;

    private static string Hash(string text)
    {
        uint h = 2166136261;
        foreach (var b in Encoding.UTF8.GetBytes(text))
        {
            h = (h ^ b) * 16777619;
        }

        return h.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
    }
}
