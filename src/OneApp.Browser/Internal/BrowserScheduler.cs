using System.Runtime.Versioning;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>The clock of every custom element's components: <c>setTimeout</c> in the page, calling back into .NET on the page's one thread.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserScheduler : IUiScheduler
{
    private static readonly Dictionary<int, Handle> Live = [];
    private static int _next;

    public static BrowserScheduler Instance { get; } = new();

    public IDisposable Schedule(TimeSpan delay, Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        // setTimeout takes a 32-bit number of milliseconds; a longer delay is clamped (the caller's timer is long past by then).
        int ms = (int)Math.Clamp(Math.Ceiling(delay.TotalMilliseconds), 0, int.MaxValue);
        int id = ++_next;
        var handle = new Handle(id, callback);
        Live[id] = handle;
        Interop.StartTimer(id, ms);
        return handle;
    }

    /// <summary>Called by the bridge when a timer expires.</summary>
    internal static void Fire(int id)
    {
        if (Live.Remove(id, out Handle? h))
        {
            h.Callback();
        }
    }

    private sealed class Handle(int id, Action callback) : IDisposable
    {
        public Action Callback { get; } = callback;

        public void Dispose()
        {
            if (Live.Remove(id))
            {
                Interop.StopTimer(id);
            }
        }
    }
}
