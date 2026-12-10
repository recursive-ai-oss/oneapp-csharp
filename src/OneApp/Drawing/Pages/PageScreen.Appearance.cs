namespace OneApp.Rendering;

// The user's colour scheme and motion preference, as the page's media queries see them (Media Queries 5 sections 11.1 and 11.4; CSS Color Adjust 1 section 2).
internal sealed partial class PageScreen
{
    private bool _dark;
    private bool _reducedMotion;

    /// <summary>
    /// Sets what <c>prefers-color-scheme</c> and <c>prefers-reduced-motion</c> answer. A page that already exists is created again from its document
    /// (the engine fixes these two values when a page is made), so focus, scroll positions and typed values of a running page start over.
    /// </summary>
    internal void SetAppearance(bool dark, bool reducedMotion)
    {
        if (dark == _dark && reducedMotion == _reducedMotion)
        {
            return;
        }

        _dark = dark;
        _reducedMotion = reducedMotion;
        if (Interactive is not null)
        {
            Refresh();
        }

        _changed = true;
    }
}
