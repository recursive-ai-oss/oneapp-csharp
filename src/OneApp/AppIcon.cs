using System.Reflection;
using System.Runtime.InteropServices;
using OneImage;
using OneImage.Svg;
using OnePlatform;

namespace OneApp;

/// <summary>
/// The application's own icon as pictures the window system and the tray can draw without an installed icon theme entry. It comes from
/// <see cref="AppOptions.Icon"/>, <see cref="AppOptions.IconFile"/>, or the file named by the project's <c>OneAppIcon</c> property, which the
/// build embeds in the app.
/// </summary>
internal static class AppIcon
{
    /// <summary>The name of the embedded resource the build adds for <c>OneAppIcon</c>.</summary>
    public const string ResourceName = "OneApp.AppIcon";

    private const int LargestSize = 256;
    private const int MaxBytes = 8 * 1024 * 1024;

    /// <summary>Finds and decodes the icon, or returns null when the app has none.</summary>
    /// <exception cref="ArgumentException">The icon the app named in its options cannot be read or decoded.</exception>
    public static IReadOnlyList<IconImage>? Load(AppOptions options)
    {
        if (options.Icon is { } bytes)
        {
            return Decode(bytes) ?? throw new ArgumentException("AppOptions.Icon is not a PNG, JPEG, WebP or SVG picture the image decoder reads.", nameof(options));
        }

        if (options.IconFile is { } path)
        {
            byte[] data;
            try
            {
                data = File.ReadAllBytes(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new ArgumentException($"AppOptions.IconFile '{path}' cannot be read: {e.Message}", nameof(options), e);
            }

            return Decode(data) ?? throw new ArgumentException($"AppOptions.IconFile '{path}' is not a picture the image decoder reads.", nameof(options));
        }

        // The embedded one is the build's doing, not a choice made in code: a damaged file only means no icon.
        using var stream = Assembly.GetEntryAssembly()?.GetManifestResourceStream(ResourceName);
        if (stream is null || stream.Length > MaxBytes)
        {
            return null;
        }

        var embedded = new byte[stream.Length];
        stream.ReadExactly(embedded);
        return Decode(embedded);
    }

    /// <summary>Decodes a raster picture or an SVG; null when it cannot be decoded within limits.</summary>
    public static IReadOnlyList<IconImage>? Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0 || data.Length > MaxBytes)
        {
            return null;
        }

        var svg = LooksLikeSvg(data);
        try
        {
            var limits = new ImageLimits { MaxDimension = svg ? 16384 : 8192, MaxPixelsPerFrame = 64L * 1024 * 1024, MaxFrames = 1, MaxTotalPixels = 64L * 1024 * 1024 };
            var image = Image.Load(data.ToArray(), new LoadOptions
            {
                Configuration = svg ? new ImageConfiguration().Add(SvgFormat.Instance) : ImageConfiguration.Default,
                Limits = limits,
                AutoOrient = true,
            });
            var (w, h) = (image.Width, image.Height);
            if (svg || Math.Max(w, h) > LargestSize)
            {
                // Rendered at the largest size, from which the platform layer makes the smaller ones.
                var scale = (double)LargestSize / Math.Max(w, h);
                image = image.Resize(Math.Max(1, (int)Math.Round(w * scale)), Math.Max(1, (int)Math.Round(h * scale)), Fit.Stretch);
            }

            var pixels = MemoryMarshal.AsBytes(image.ToArray<Rgba32>().AsSpan());
            return [new IconImage(image.Width, image.Height, pixels)];
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static bool LooksLikeSvg(ReadOnlySpan<byte> data)
    {
        // PNG, JPEG and WebP start with binary signatures; an SVG is XML text.
        var head = data[..Math.Min(data.Length, 512)];
        var i = 0;
        while (i < head.Length && (head[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' || (i == 0 && head.Length >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF)))
        {
            i += i == 0 && head[0] == 0xEF ? 3 : 1;
        }

        return i < head.Length && head[i] == (byte)'<';
    }

    /// <summary>True when the icon theme dirs of this user hold a picture of that name (so a host may be told the name).</summary>
    public static bool IsInstalled(string name)
    {
        if (name.Length == 0 || name.AsSpan().IndexOfAny('/', '\\') >= 0)
        {
            return false;
        }

        var roots = new List<string>();
        var home = Environment.GetEnvironmentVariable("HOME");
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrEmpty(dataHome))
        {
            roots.Add(Path.Combine(dataHome, "icons"));
        }
        else if (!string.IsNullOrEmpty(home))
        {
            roots.Add(Path.Combine(home, ".local", "share", "icons"));
        }

        if (!string.IsNullOrEmpty(home))
        {
            roots.Add(Path.Combine(home, ".icons"));
        }

        var dirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        foreach (var dir in string.IsNullOrEmpty(dirs) ? ["/usr/local/share", "/usr/share"] : dirs.Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            roots.Add(Path.Combine(dir, "icons"));
        }

        roots.Add("/usr/share/pixmaps");
        foreach (var root in roots)
        {
            try
            {
                if (Directory.Exists(root) && Directory.EnumerateFiles(root, name + ".*", SearchOption.AllDirectories).Any(f => f.EndsWith(".png", StringComparison.Ordinal) || f.EndsWith(".svg", StringComparison.Ordinal) || f.EndsWith(".xpm", StringComparison.Ordinal)))
                {
                    return true;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // An unreadable folder holds nothing we can name.
            }
        }

        return false;
    }
}
