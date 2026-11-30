using OneUI.Components;

namespace OneApp.Components;

/// <summary>
/// The clock of a native window's components: each timer is a <see cref="System.Threading.Timer"/> whose expiry is posted to the app's UI
/// thread. <see cref="AppHost.Post"/> wakes the loop, so the loop sleeps in the window system until the moment a timer is due and nothing polls.
/// </summary>
internal sealed class HostScheduler(AppHost host) : IUiScheduler
{
    /// <inheritdoc/>
    public IDisposable Schedule(TimeSpan delay, Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return new Handle(host, delay, callback);
    }

    private sealed class Handle : IDisposable
    {
        private readonly AppHost _host;
        private readonly Action _callback;
        private readonly Timer _timer;
        private volatile bool _cancelled;

        public Handle(AppHost host, TimeSpan delay, Action callback)
        {
            _host = host;
            _callback = callback;
            _timer = new Timer(static s => ((Handle)s!).Expired(), this, delay, Timeout.InfiniteTimeSpan);
        }

        // Runs on a thread-pool thread: only hands the work to the UI thread, which re-checks for a cancellation that arrived meanwhile.
        private void Expired() => _host.Post(() =>
        {
            if (!_cancelled)
            {
                _callback();
            }
        });

        public void Dispose()
        {
            _cancelled = true;
            _timer.Dispose();
        }
    }
}
