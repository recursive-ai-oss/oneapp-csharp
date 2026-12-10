using OnePlatform;

namespace OneApp;

// What this window's page sees of the operating system's appearance, and the window's own choices (Media Queries 5 sections 11 and 12).
public sealed partial class AppWindow
{
    private ColorSchemePreference _colorScheme;
    private bool? _followTextScale;
    private double _textZoom = 1;

    /// <summary>
    /// The colour scheme this window shows. <see cref="ColorSchemePreference.System"/> (the default) takes <see cref="AppHost.ColorScheme"/>, which itself follows the
    /// operating system unless the app chose. Setting it restyles the page. Call on the UI thread.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="ColorSchemePreference"/>.</exception>
    public ColorSchemePreference ColorScheme
    {
        get => _colorScheme;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            _colorScheme = value;
            FollowAppearance();
        }
    }

    /// <summary>
    /// Whether the operating system's text size scales this window's page. The default follows <see cref="AppOptions.FollowTextScale"/> (true): the page is laid out
    /// at the system's text scale times the display scale, as a mobile browser zooms text, so every length in the page grows with it. Setting
    /// it changes the page now. Call on the UI thread.
    /// </summary>
    public bool FollowTextScale
    {
        get => _followTextScale ?? _host.Options.FollowTextScale;
        set
        {
            _followTextScale = value;
            FollowAppearance();
        }
    }

    /// <summary>
    /// What this window's page shows: the system's appearance (<see cref="AppHost.SystemAppearance"/>) with the colour scheme this window and the app chose
    /// (<see cref="ColorScheme"/>, <see cref="AppHost.ColorScheme"/>) and the text scale it follows (<see cref="TextZoom"/>). Call on the UI thread.
    /// </summary>
    public SystemAppearance Appearance => Effective(_host.SystemAppearance);

    /// <summary>The factor the page is zoomed by for the system's text size: 1 when <see cref="FollowTextScale"/> is off or the system's size is normal.</summary>
    public double TextZoom => _textZoom;

    private SystemAppearance Effective(SystemAppearance system)
    {
        var preference = _colorScheme != ColorSchemePreference.System ? _colorScheme : _host.ColorScheme;
        var scheme = preference switch
        {
            ColorSchemePreference.Light => OnePlatform.ColorScheme.Light,
            ColorSchemePreference.Dark => OnePlatform.ColorScheme.Dark,
            _ => system.ColorScheme,
        };
        return system with { ColorScheme = scheme, TextScale = FollowTextScale ? system.TextScale : 1 };
    }

    // A new window takes its options' choices before its first page exists, so the page is made in the right scheme.
    internal void StartAppearance(ColorSchemePreference scheme, bool? followTextScale)
    {
        _colorScheme = scheme;
        _followTextScale = followTextScale;
        FollowAppearance();
    }

    // Reads the system's appearance and restyles the page when what it shows changed.
    internal void FollowAppearance()
    {
        var shown = Appearance;
        _textZoom = shown.TextScale;
        var hadPage = _screen.Interactive is not null;
        _screen.SetAppearance(shown.ColorScheme == OnePlatform.ColorScheme.Dark, shown.ReducedMotion);
        if (hadPage)
        {
            // Make the page again now, so a reader right after the change (a listener of AppearanceChanged) finds it restyled and not absent.
            EnsurePage();
        }

        DrawPending = true;
    }
}
