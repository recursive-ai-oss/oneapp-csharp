using OnePlatform;

namespace OneApp;

// The operating system's appearance and the app's own choice of colour scheme (Media Queries 5 sections 11 and 12).
public sealed partial class AppHost
{
    private ColorSchemePreference _colorScheme;

    /// <summary>
    /// What the operating system says now: colour scheme, reduced motion, reduced transparency, contrast, forced colours, accent colour, text scale and
    /// pointer capabilities. Not affected by <see cref="ColorScheme"/>; see <see cref="AppWindow.Appearance"/> for what one window shows. Call on the UI thread.
    /// </summary>
    public SystemAppearance SystemAppearance => _app.Appearance;

    /// <summary>
    /// Raised on the UI thread after the system's appearance changed (the user switched to dark mode, turned reduced motion on, changed the text size) and the
    /// windows have followed it. The argument is the new <see cref="SystemAppearance"/>.
    /// </summary>
    public event Action<SystemAppearance>? AppearanceChanged;

    /// <summary>
    /// The colour scheme the app's windows show: <see cref="ColorSchemePreference.System"/> (the default) follows the operating system; <c>Light</c> or <c>Dark</c>
    /// fixes it, the usual in-app theme setting. A window can override it with <see cref="AppWindow.ColorScheme"/>. Setting it restyles every open page. Call on the UI thread.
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

            if (_colorScheme == value)
            {
                return;
            }

            _colorScheme = value;
            FollowAppearance();
        }
    }

    // Every window reads the system's appearance again and restyles if what it shows changed.
    internal void FollowAppearance(bool raise = false)
    {
        foreach (var w in _windows.ToArray())
        {
            w.FollowAppearance();
        }

        if (raise)
        {
            AppearanceChanged?.Invoke(_app.Appearance);
        }
    }
}
