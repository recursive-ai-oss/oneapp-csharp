using OneRender.Interaction;
using RecursiveAI.OneGpu;

namespace OneApp;

/// <summary>
/// Renders an HTML page to pixels without a window, through either of the two paths an app uses: OneRender's own rasterizer, and the GPU
/// renderer that draws the app's window. A tool compares the two, or one against a committed reference.
/// </summary>
public static class PageCapture
{
    /// <summary>Paints the page with OneRender's rasterizer. Needs no GPU or display.</summary>
    /// <param name="html">The document.</param>
    /// <param name="width">Width in device pixels, at least 1.</param>
    /// <param name="height">Height in device pixels, at least 1.</param>
    /// <param name="scale">Device pixels per CSS pixel. Default 1.</param>
    /// <param name="setup">Runs once the page exists, before it is painted (set control values, add listeners).</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A size or the scale is not positive.</exception>
    public static CapturedFrame Rasterize(string html, int width, int height, float scale = 1f, Action<InteractivePage>? setup = null)
    {
        Check(html, width, height, scale);
        using var drawer = new PageDrawer(null, []);
        var screen = drawer.CreateScreen(html, setup);
        screen.Prepare(width, height, scale, 0);
        return PageDrawer.Rasterize(screen, width, height, scale);
    }

    /// <summary>Draws the page on the GPU into an offscreen image, the way the window draws it, and reads it back.</summary>
    /// <param name="html">The document.</param>
    /// <param name="width">Width in device pixels, at least 1.</param>
    /// <param name="height">Height in device pixels, at least 1.</param>
    /// <param name="scale">Device pixels per CSS pixel. Default 1.</param>
    /// <param name="setup">Runs once the page exists, before it is drawn.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A size or the scale is not positive.</exception>
    /// <exception cref="GpuException">No GPU device could be made.</exception>
    public static CapturedFrame RenderOnGpu(string html, int width, int height, float scale = 1f, Action<InteractivePage>? setup = null)
    {
        Check(html, width, height, scale);
        using var device = GpuBackends.CreateDevice(new GpuDeviceOptions { ApplicationName = "OneApp capture" });
        using var drawer = new PageDrawer(device, []);
        var screen = drawer.CreateScreen(html, setup);
        screen.Prepare(width, height, scale, 0);
        return drawer.CaptureGpu(screen, width, height, scale);
    }

    private static void Check(string html, int width, int height, float scale)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(scale, 0f);
    }
}
