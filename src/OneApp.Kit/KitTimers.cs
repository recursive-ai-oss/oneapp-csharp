namespace OneApp.Kit;

/// <summary>
/// A fallback clock for the kit's timed behaviour (a tooltip's open delay, a toast's auto-dismiss) in a host that gives its
/// <see cref="OneUI.Components.UiContext"/> no <see cref="OneUI.Components.UiContext.Scheduler"/>. The OneApp native host and the browser bridge
/// set one, so apps there never need this; a tooltip then opens at once and a toast stays only when neither exists.
/// </summary>
/// <remarks>Set <see cref="Scheduler"/> once at start-up on the UI thread. The scheduler's callbacks must run on the UI thread. The context's scheduler wins when both exist.</remarks>
public static class KitTimers
{
    /// <summary>
    /// Runs an action once after a delay and returns a handle whose disposal cancels it, or null for no scheduler. The action must run
    /// on the UI thread.
    /// </summary>
    public static Func<TimeSpan, Action, IDisposable>? Scheduler { get; set; }

    /// <summary>
    /// Installs a scheduler built on <see cref="System.Threading.Timer"/> that hands each expiry to <paramref name="post"/>, which must
    /// run the action on the UI thread (for example the app host's post-to-UI-thread call).
    /// </summary>
    /// <param name="post">Queues an action to the UI thread; it may be called from any thread.</param>
    /// <exception cref="ArgumentNullException"><paramref name="post"/> is null.</exception>
    public static void UseSystemTimers(Action<Action> post)
    {
        ArgumentNullException.ThrowIfNull(post);
        Scheduler = (delay, action) => new Timer(_ => post(action), null, delay, Timeout.InfiniteTimeSpan);
    }

    internal static IDisposable? After(TimeSpan delay, Action action) => Scheduler?.Invoke(delay, action);
}
