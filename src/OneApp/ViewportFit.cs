namespace OneApp;

/// <summary>
/// How a page on a phone or tablet meets the system bars, the display cut-out and the gesture area: the <c>viewport-fit</c> of the CSS Round
/// Display specification. Desktop windows have none of these and ignore it.
/// </summary>
public enum ViewportFit
{
    /// <summary>The page is laid out inside the area the bars and cut-outs leave free, as a browser does by default. The canvas colour shows behind the bars. <c>env(safe-area-inset-*)</c> is 0.</summary>
    Auto,

    /// <summary>The page covers the whole window and draws under the bars. <c>--safe-area-inset-top</c>, <c>-right</c>, <c>-bottom</c> and <c>-left</c> on the root element give the part each bar covers.</summary>
    Cover,
}
