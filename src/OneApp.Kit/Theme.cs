using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The root of a themed subtree. It declares the design tokens as CSS custom properties (light, or dark when <see cref="Dark"/> is set),
/// paints the page background and sets the base text style; every kit component reads the tokens from its nearest <see cref="Theme"/>.
/// </summary>
/// <remarks>
/// To restyle an app, put an element inside the theme and override tokens on it (<c>.my-app { --primary: oklch(0.55 0.2 260); }</c>);
/// custom properties inherit, so everything below sees the override. Use on the UI thread only, like every component.
/// </remarks>
public partial class Theme
{
    /// <summary>Whether the dark token set applies to this subtree.</summary>
    [Param]
    public partial bool Dark { get; set; }
}
