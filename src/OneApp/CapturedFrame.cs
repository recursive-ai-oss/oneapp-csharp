using System.Runtime.InteropServices;
using OneImage;

namespace OneApp;

/// <summary>How far apart two frames of the same size are, per colour channel (0 to 255) over every pixel.</summary>
/// <param name="Max">The largest difference of any channel of any pixel.</param>
/// <param name="Mean">The mean difference over all colour channels of all pixels.</param>
/// <param name="ShareAbove">The share of pixels (0 to 1) whose worst channel differs by more than the tolerance given to <see cref="CapturedFrame.Compare"/>.</param>
public readonly record struct FrameDifference(int Max, double Mean, double ShareAbove);

/// <summary>One captured frame: straight RGBA, 8 bits per channel, sRGB-encoded, row by row from the top left.</summary>
public sealed class CapturedFrame
{
    private readonly byte[] _rgba;

    /// <summary>Creates a frame from pixels it takes ownership of.</summary>
    /// <param name="width">Width in device pixels, at least 1.</param>
    /// <param name="height">Height in device pixels, at least 1.</param>
    /// <param name="rgba">Exactly <c>width * height * 4</c> bytes.</param>
    /// <param name="source">What produced the frame, for messages (<c>"gpu: llvmpipe"</c>, <c>"rasterizer"</c>).</param>
    /// <exception cref="ArgumentException">The size or the pixel count is wrong.</exception>
    public CapturedFrame(int width, int height, byte[] rgba, string source)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        ArgumentNullException.ThrowIfNull(source);
        if (width < 1 || height < 1 || (long)width * height * 4 != rgba.Length)
        {
            throw new ArgumentException($"A {width}x{height} frame needs {(long)width * height * 4} bytes, not {rgba.Length}.", nameof(rgba));
        }

        Width = width;
        Height = height;
        _rgba = rgba;
        Source = source;
    }

    /// <summary>Width in device pixels.</summary>
    public int Width { get; }

    /// <summary>Height in device pixels.</summary>
    public int Height { get; }

    /// <summary>What produced the frame.</summary>
    public string Source { get; }

    /// <summary>The pixels as RGBA, 4 bytes per pixel.</summary>
    public ReadOnlySpan<byte> Rgba => _rgba;

    // The frame's own array, for a caller that made the frame and will not use it again (the window's CPU presenter reorders it in place).
    internal byte[] Pixels => _rgba;

    /// <summary>Encodes the frame as a PNG.</summary>
    /// <returns>The PNG file's bytes.</returns>
    public byte[] ToPng()
    {
        var image = Image.FromPixels<Rgba32>(MemoryMarshal.Cast<byte, Rgba32>(_rgba.AsSpan()), Width, Height);
        using var stream = new MemoryStream();
        image.Save(stream, PngFormat.Instance);
        return stream.ToArray();
    }

    /// <summary>Writes the frame as a PNG file, creating its folder.</summary>
    /// <param name="path">The file to write.</param>
    /// <exception cref="IOException">The file could not be written.</exception>
    public void SavePng(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(path, ToPng());
    }

    /// <summary>Compares two frames of the same size.</summary>
    /// <param name="a">One frame.</param>
    /// <param name="b">The other.</param>
    /// <param name="tolerance">A pixel counts towards <see cref="FrameDifference.ShareAbove"/> when its worst colour channel differs by more than this.</param>
    /// <returns>The differences.</returns>
    /// <exception cref="ArgumentException">The frames differ in size.</exception>
    public static FrameDifference Compare(CapturedFrame a, CapturedFrame b, int tolerance = 8)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Width != b.Width || a.Height != b.Height)
        {
            throw new ArgumentException($"The frames are {a.Width}x{a.Height} and {b.Width}x{b.Height}.");
        }

        var max = 0;
        long sum = 0;
        var over = 0;
        var pixels = a.Width * a.Height;
        for (var p = 0; p < pixels; p++)
        {
            var worst = 0;
            for (var c = 0; c < 3; c++)
            {
                var d = Math.Abs(a._rgba[(p * 4) + c] - b._rgba[(p * 4) + c]);
                sum += d;
                worst = Math.Max(worst, d);
            }

            max = Math.Max(max, worst);
            if (worst > tolerance)
            {
                over++;
            }
        }

        return new FrameDifference(max, sum / (pixels * 3.0), over / (double)pixels);
    }
}
