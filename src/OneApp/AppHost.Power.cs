using OnePlatform;
using EventKind = OnePlatform.PlatformEventKind;

namespace OneApp;

/// <summary>A change of the machine's power or presence state, as <see cref="AppHost.PowerChanged"/> reports it.</summary>
/// <param name="Kind">What changed: sleep, wake, the lock screen, the user going idle or coming back, or mains and battery.</param>
/// <param name="Source">For <see cref="PowerEventKind.PowerSourceChanged"/>, the new source; otherwise <see cref="PowerSource.Unknown"/>.</param>
public readonly record struct PowerChange(PowerEventKind Kind, PowerSource Source);

// Sleep and wake, the lock screen, the user going idle, mains and battery, and holds that keep the machine awake.
public sealed partial class AppHost
{
    private const int PowerLogLimit = 64;
    private readonly List<PowerChange> _powerLog = [];
    private Action<PowerChange>? _powerChanged;

    /// <summary>
    /// Raised on the UI thread when the machine sleeps or wakes, the screen locks or unlocks, the user goes idle or comes back, or the power source
    /// changes. Each is a change of state: a repeat is not raised. Subscribing starts the watching (nothing is watched while no one listens), and
    /// <see cref="PowerCapabilities"/> says which events this system can send. Idle and active events need <see cref="PlatformPower.SetIdleThreshold"/>.
    /// Pages keep what the web gives them: <c>document.visibilityState</c> does not follow these, since a locked or idle machine is not a hidden tab.
    /// </summary>
    public event Action<PowerChange>? PowerChanged
    {
        add
        {
            _powerChanged += value;
            StartWatchingPower();
        }
        remove => _powerChanged -= value;
    }

    /// <summary>What this system reports of power and presence: which events arrive and which queries and holds work.</summary>
    /// <returns>The capability flags of <see cref="PlatformApp.Power"/>.</returns>
    public PowerCapabilities PowerCapabilities => _app.Power.Capabilities;

    /// <summary>
    /// Keeps the machine from sleeping, or the screen from dimming and locking, until the returned object is disposed, for as long as the app records
    /// or transfers something. Release it when the work stops; ending the process releases it too.
    /// </summary>
    /// <param name="what">What to hold back.</param>
    /// <param name="reason">A short sentence the system may show to the user ("Recording a meeting").</param>
    /// <returns>The hold; disposing it twice is fine.</returns>
    /// <exception cref="ArgumentException"><paramref name="what"/> names nothing or <paramref name="reason"/> is empty or longer than 256 characters.</exception>
    /// <exception cref="OnePlatform.Shell.ShellUnavailableException">This system has no way to hold what was asked.</exception>
    public IDisposable PreventSleep(PowerInhibit what, string reason) => _app.Power.PreventSleep(what, reason);

    // The first read of Power is what turns the system's watchers on.
    private void StartWatchingPower() => _ = _app.Power;

    // Power events are the app's, not a window's.
    private bool RoutePower(in PlatformEvent e)
    {
        if (e.Kind != EventKind.Power)
        {
            return false;
        }

        var change = new PowerChange(e.PowerKind, e.PowerKind == PowerEventKind.PowerSourceChanged ? e.PowerSource : PowerSource.Unknown);
        if (_powerLog.Count == PowerLogLimit)
        {
            _powerLog.RemoveAt(0);
        }

        _powerLog.Add(change);
        _powerChanged?.Invoke(change);
        return true;
    }

    /// <summary>The power events seen since the host started watching, oldest first, at most 64; for the harness.</summary>
    internal IReadOnlyList<PowerChange> PowerLog => _powerLog;
}
