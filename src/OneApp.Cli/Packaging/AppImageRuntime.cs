using System.Security.Cryptography;

namespace OneApp.Cli.Packaging;

/// <summary>
/// The AppImage type 2 runtime: the small ELF program that sits in front of the squashfs image, mounts it and runs <c>AppRun</c>. It is the
/// AppImage project's own released binary, fetched when first needed, checked against a pinned SHA-256 and kept in the user's cache folder.
/// Nothing of it is stored in this repository. <c>ONEAPP_APPIMAGE_RUNTIME</c> names a local copy to use instead of downloading; it is
/// checked against the same hash.
/// </summary>
internal static class AppImageRuntime
{
    private const string Release = "20251108";

    private static readonly Dictionary<string, string> Hashes = new(StringComparer.Ordinal)
    {
        ["x86_64"] = "2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d",
        ["aarch64"] = "00cbdfcf917cc6c0ff6d3347d59e0ca1f7f45a6df1a428a0d6d8a78664d87444",
    };

    public static async Task<byte[]> GetAsync(string arch)
    {
        var expected = Hashes.GetValueOrDefault(arch) ?? throw new CliException("unsupported", $"There is no AppImage runtime for '{arch}'.", 2);
        if (Environment.GetEnvironmentVariable("ONEAPP_APPIMAGE_RUNTIME") is { Length: > 0 } local)
        {
            var bytes = File.Exists(local)
                ? await File.ReadAllBytesAsync(local).ConfigureAwait(false)
                : throw new CliException("runtime_missing", $"ONEAPP_APPIMAGE_RUNTIME points at '{local}', which does not exist.", 2);
            return Verify(bytes, expected, local);
        }

        var cache = Path.Combine(CacheHome(), "oneapp", "appimage-runtime", Release + "-" + arch);
        if (File.Exists(cache))
        {
            var cached = await File.ReadAllBytesAsync(cache).ConfigureAwait(false);
            if (Hash(cached) == expected)
            {
                return cached;
            }
        }

        var url = $"https://github.com/AppImage/type2-runtime/releases/download/{Release}/runtime-{arch}";
        byte[] downloaded;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            downloaded = await http.GetByteArrayAsync(url).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new CliException(
                "runtime_unavailable",
                $"The AppImage runtime could not be downloaded from {url} ({ex.Message}). Download it by hand and set ONEAPP_APPIMAGE_RUNTIME to the file.",
                1);
        }

        Verify(downloaded, expected, url);
        Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        var part = cache + "." + Guid.NewGuid().ToString("N") + ".part";
        await File.WriteAllBytesAsync(part, downloaded).ConfigureAwait(false);
        File.Move(part, cache, overwrite: true);
        return downloaded;
    }

    private static byte[] Verify(byte[] bytes, string expected, string from) =>
        Hash(bytes) == expected
            ? bytes
            : throw new CliException("runtime_mismatch", $"The AppImage runtime from {from} does not match the pinned SHA-256 {expected}; refusing to use it.", 1);

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string CacheHome()
    {
        var env = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        if (!string.IsNullOrEmpty(env) && Path.IsPathRooted(env))
        {
            return env;
        }

        var home = Environment.GetEnvironmentVariable("HOME");
        return string.IsNullOrEmpty(home) ? Path.GetTempPath() : Path.Combine(home, ".cache");
    }
}
