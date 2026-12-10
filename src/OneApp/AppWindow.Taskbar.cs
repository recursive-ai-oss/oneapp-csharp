using OnePlatform;
using OnePlatform.Shell;

namespace OneApp;

// Progress and a count on the app's taskbar button, dock tile or launcher icon.
public sealed partial class AppWindow
{
    private TaskbarProgressState _simProgress;
    private double _simFraction;
    private int _simBadge;

    /// <summary>
    /// Whether this window can show a badge and progress on the taskbar button (Windows), dock tile (macOS, iOS: the badge only) or launcher icon
    /// (Linux, where the shell must draw what the app sends: KDE Plasma's task manager does). A headless app answers true and remembers what it was
    /// given, so a test can read it back.
    /// </summary>
    public bool CanShowTaskbarStatus => _host.Shell.IsSimulated || Window.CanShowTaskbarStatus;

    /// <summary>The progress state last set with <see cref="SetTaskbarProgress"/>.</summary>
    public TaskbarProgressState TaskbarState => _host.Shell.IsSimulated ? _simProgress : Window.TaskbarState;

    /// <summary>The progress fraction last set, 0 to 1.</summary>
    public double TaskbarFraction => _host.Shell.IsSimulated ? _simFraction : Window.TaskbarFraction;

    /// <summary>The count last set with <see cref="SetBadgeCount"/>; 0 when there is none.</summary>
    public int BadgeCount => _host.Shell.IsSimulated ? _simBadge : Window.BadgeCount;

    /// <summary>
    /// Shows progress on the app's button in the taskbar, dock or launcher: a bar under the icon, green, red or yellow by <paramref name="state"/>, or
    /// a marquee. On macOS the dock tile belongs to the app, so the last window to set it wins. Call it on the UI thread.
    /// </summary>
    /// <param name="state">What to show; <see cref="TaskbarProgressState.None"/> clears it.</param>
    /// <param name="fraction">0 to 1, read for every state except <see cref="TaskbarProgressState.None"/> and <see cref="TaskbarProgressState.Indeterminate"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fraction"/> is outside 0..1 or not a number, or <paramref name="state"/> is not defined.</exception>
    /// <exception cref="ShellUnavailableException">This system has nowhere to show it (see <see cref="CanShowTaskbarStatus"/>: Android and the browser), or the service refused.</exception>
    public void SetTaskbarProgress(TaskbarProgressState state, double fraction = 0)
    {
        if (!_host.Shell.IsSimulated)
        {
            Window.SetTaskbarProgress(state, fraction);
            return;
        }

        if (!Enum.IsDefined(state))
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        if (!(fraction >= 0 && fraction <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(fraction), "Progress is a fraction from 0 to 1.");
        }

        _simProgress = state;
        _simFraction = state is TaskbarProgressState.None or TaskbarProgressState.Indeterminate ? 0 : fraction;
    }

    /// <summary>
    /// Shows a count on the app's icon: a red disc over the taskbar button (Windows; "9+" above 9), the dock tile's badge (macOS), the app icon badge
    /// (iOS, which needs the user's notification permission) or the launcher count (Linux). Call it on the UI thread.
    /// </summary>
    /// <param name="count">The number to show; 0 clears the badge.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    /// <exception cref="ShellUnavailableException">This system has nowhere to show it (see <see cref="CanShowTaskbarStatus"/>), or the service refused.</exception>
    public void SetBadgeCount(int count)
    {
        if (!_host.Shell.IsSimulated)
        {
            Window.SetBadgeCount(count);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(count);
        _simBadge = count;
    }
}
