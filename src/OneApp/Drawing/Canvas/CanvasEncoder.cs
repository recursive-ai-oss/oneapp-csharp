using System.Runtime.InteropServices;
using OneImage;
using OneUI.Canvas;

namespace OneApp.Rendering;

/// <summary>Encodes a canvas bitmap as PNG, JPEG or WebP for <c>toDataURL</c> and <c>toBlob</c> (HTML Standard §4.12.5).</summary>
internal static class CanvasEncoder
{
    // The qualities a browser uses when the page gives none.
    private const double DefaultJpegQuality = 0.92;
    private const double DefaultWebPQuality = 0.8;

    /// <summary>Encodes the whole bitmap. A type the encoder does not write is PNG, as the specification has it.</summary>
    /// <param name="surface">The canvas.</param>
    /// <param name="type"><c>image/png</c>, <c>image/jpeg</c> or <c>image/webp</c>.</param>
    /// <param name="quality">0 to 1 for the lossy types, or null for the default.</param>
    public static CanvasBlob Encode(CanvasSurface surface, string type, double? quality)
    {
        var rgba = surface.ToStraight(0, 0, surface.Width, surface.Height);
        var jpeg = type == "image/jpeg";
        if (jpeg)
        {
            // JPEG has no alpha: transparent areas are black, as the bitmap's own colour under them is.
            for (var i = 0; i < rgba.Length; i += 4)
            {
                var a = rgba[i + 3];
                rgba[i] = (byte)((rgba[i] * a + 127) / 255);
                rgba[i + 1] = (byte)((rgba[i + 1] * a + 127) / 255);
                rgba[i + 2] = (byte)((rgba[i + 2] * a + 127) / 255);
                rgba[i + 3] = 255;
            }
        }

        var image = Image.FromPixels<Rgba32>(MemoryMarshal.Cast<byte, Rgba32>(rgba.AsSpan()), surface.Width, surface.Height);
        using var stream = new MemoryStream();
        try
        {
            switch (type)
            {
                case "image/jpeg":
                    image.Save(stream, JpegFormat.Instance, new SaveOptions { EncoderOptions = new JpegEncoderOptions { Quality = Percent(quality ?? DefaultJpegQuality) } });
                    return new CanvasBlob(type, stream.ToArray());
                case "image/webp":
                    image.Save(stream, WebPFormat.Instance, new SaveOptions { EncoderOptions = new WebPEncoderOptions { Quality = Percent(quality ?? DefaultWebPQuality) } });
                    return new CanvasBlob(type, stream.ToArray());
            }
        }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            // An encoder that cannot write this picture leaves the PNG, the one format every canvas can give.
            stream.SetLength(0);
        }

        image.Save(stream, PngFormat.Instance);
        return new CanvasBlob("image/png", stream.ToArray());
    }

    private static int Percent(double quality) => Math.Clamp((int)Math.Round(quality * 100), 0, 100);
}
