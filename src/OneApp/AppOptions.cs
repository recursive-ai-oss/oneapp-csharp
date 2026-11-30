using OnePlatform;
using OneRender.Interaction;

namespace OneApp;

/// <summary>What an <see cref="AppHost"/> shows and how its window starts.</summary>
public sealed class AppOptions
{
    /// <summary>Creates options for a page.</summary>
    /// <param name="html">The document: HTML with inline <c>&lt;style&gt;</c> and style attributes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    public AppOptions(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        Html = html;
    }

    /// <summary>The document to show.</summary>
    public string Html { get; }

    /// <summary>The window's title. Default <c>"OneApp"</c>.</summary>
    public string Title { get; init; } = "OneApp";

    /// <summary>The window's initial width in pixels. Default 960.</summary>
    public int Width { get; init; } = 960;

    /// <summary>The window's initial height in pixels. Default 640.</summary>
    public int Height { get; init; } = 640;

    /// <summary>
    /// The windowing backend. <see cref="PlatformBackendKind.Auto"/> (the default) uses the session's, and a headless window when there is none.
    /// </summary>
    public PlatformBackendKind Backend { get; init; } = PlatformBackendKind.Auto;

    /// <summary>The display to connect to, such as a Wayland socket name; null uses the process's environment.</summary>
    public string? DisplayName { get; init; }

    /// <summary>
    /// Extra font files (TTF/OTF/TTC bytes) added to the fonts that ship with OneRender. Their family names come from the files.
    /// </summary>
    public IReadOnlyList<byte[]> Fonts { get; init; } = [];

    /// <summary>
    /// Whether to draw on the GPU. When false (or when no GPU device can be made) the window is not drawn and only the rasterizer capture
    /// works; this is for tests and tools on machines without a GPU.
    /// </summary>
    public bool UseGpu { get; init; } = true;

    /// <summary>
    /// Runs on the UI thread every time the page is created: once at the start and again after each size or scale change, because a page cannot yet
    /// be resized in place. Register DOM listeners and set control values here so they survive.
    /// </summary>
    public Action<InteractivePage>? Setup { get; init; }

    /// <summary>
    /// Where a development build listens for tools and agents driving the app over MCP (see <c>docs/harness.md</c>): <c>unix:PATH</c>,
    /// <c>unix:auto</c> (a socket in a private per-user folder), or <c>tcp:PORT</c> (loopback only, with a token; port 0 picks one).
    /// Null reads the <c>ONEAPP_HARNESS</c> environment variable, and with neither set nothing listens. Release builds ignore the setting and
    /// never listen.
    /// </summary>
    public string? Harness { get; init; }
}
