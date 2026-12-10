using System.Net.NetworkInformation;

namespace OneApp;

// The events the system raises at every window's page: the network coming and going, the language changing.
public sealed partial class AppHost
{
    private bool _watchingNetwork;
    private bool _online = true;

    /// <summary>
    /// Raises <c>languagechange</c> at the window of every page, as a browser does when the person changes their preferred languages. The operating
    /// systems OneApp runs on give a program no portable notice of that, so the app calls this when it knows (its own language setting, or a
    /// platform notice of its own). Call it on the UI thread.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The host is disposed.</exception>
    public void NotifyLanguageChanged()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RaiseWindowEventEverywhere("languagechange");
    }

    // A component started listening for a type on its window or document: starts watching what raises it. The network is only watched once a page asks.
    internal void WatchSystemEvent(string type)
    {
        if (type is not ("online" or "offline") || _watchingNetwork)
        {
            return;
        }

        _watchingNetwork = true;
        try
        {
            _online = NetworkInterface.GetIsNetworkAvailable();
            NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or NetworkInformationException)
        {
            // A platform with no network notices (the mobile ones, a sandbox): the page never hears online or offline there.
        }
    }

    // Runs on a thread of the system's. HTML: online and offline fire at the window when the browser's idea of being connected changes.
    private void OnNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e) => Post(() => NetworkChanged(e.IsAvailable));

    internal void NetworkChanged(bool online)
    {
        if (_disposed || online == _online)
        {
            return;
        }

        _online = online;
        RaiseWindowEventEverywhere(online ? "online" : "offline");
    }

    private void RaiseWindowEventEverywhere(string type)
    {
        foreach (var w in _windows.ToArray())
        {
            if (!w.IsClosed)
            {
                w.RaiseWindowEvent(type);
            }
        }
    }

    private void StopWatchingSystem()
    {
        if (_watchingNetwork)
        {
            NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
            _watchingNetwork = false;
        }
    }
}
