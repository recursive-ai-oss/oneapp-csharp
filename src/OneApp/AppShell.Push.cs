using OnePlatform;
using OnePlatform.Shell;

namespace OneApp;

// Push notifications on Android and iOS: the device's token, the messages that arrive while the app runs, and the one the user tapped.
public sealed partial class AppShell
{
    private PushService? _push;
    private PushToken? _pushToken;
    private Func<PushMessage, bool>? _showPushInForeground;

    /// <summary>
    /// Chooses, for each push message with a title or body that arrives while the app is in front, whether the system shows it as a notification too:
    /// return true to show it, false to keep it to <see cref="PushReceived"/>. Null (the default) leaves each phone's own behaviour: iOS shows its
    /// banner, Android shows nothing. Called on the UI thread just before <see cref="PushReceived"/>. A message that arrives while the app is away is
    /// always shown by the system. Set it before or after the first registration; it applies from the next message.
    /// </summary>
    public Func<PushMessage, bool>? ShowPushInForeground
    {
        get => _showPushInForeground;
        set
        {
            _showPushInForeground = value;
            if (_push is { } service)
            {
                service.ShowInForeground = value;
            }
        }
    }

    /// <summary>True on Android and iOS, where the system can deliver push messages to the app.</summary>
    public static bool PushSupported => PushService.IsSupported;

    /// <summary>The device's current push token, or null before <see cref="RegisterForPushAsync"/> succeeded and after <see cref="UnregisterFromPushAsync"/>. Read it on the UI thread.</summary>
    public PushToken? PushToken => _pushToken;

    /// <summary>
    /// Raised on the UI thread when the system gives the app a new push token: the first one after <see cref="RegisterForPushAsync"/>, and any
    /// refresh later. Send the value to the app's server each time; the old one may stop working.
    /// </summary>
    public event Action<PushToken>? PushTokenChanged;

    /// <summary>
    /// Raised on the UI thread for a message that arrives while the app is running (an iOS app in front or with a silent push, an Android app in front).
    /// A message with a title and body that arrives while the app is away is shown by the system instead and reaches the app as <see cref="PushOpened"/>
    /// if the user taps it.
    /// </summary>
    public event Action<PushMessage>? PushReceived;

    /// <summary>
    /// Raised on the UI thread when the user taps a push notification, including the one that started the app. Subscribe before the first window
    /// opens (in the app's constructor or <c>Main</c>) so a tap that launched the app is not missed, and set <see cref="AppOptions.Push"/> so the
    /// service is open from the start.
    /// </summary>
    public event Action<PushMessage>? PushOpened;

    /// <summary>
    /// Registers the device with the system's push service and gives its token. On iOS the first call shows the system's notification prompt; the
    /// token is an Apple device token in hex (<see cref="PushProvider.Apns"/>), for the sandbox or production service by how the app is signed.
    /// On Android the token comes from Google Play services with the sender id in <see cref="AppOptions.Push"/>, or from the optional Firebase
    /// adapter (see <c>docs/push.md</c>); without either, the call throws <see cref="PushException"/> with <see cref="PushFailure.NotAvailable"/> or
    /// <see cref="PushFailure.NotConfigured"/>. Later refreshes arrive as <see cref="PushTokenChanged"/>.
    /// </summary>
    /// <param name="requestPermission">True shows the notification prompt the first time; false registers without asking, enough for data-only messages.</param>
    /// <param name="cancellationToken">Stops waiting; the registration may still finish and raise <see cref="PushTokenChanged"/>.</param>
    /// <returns>The token. Continues on the UI thread.</returns>
    /// <exception cref="ShellUnavailableException">Not on a phone, or the app runs on stand-ins (headless): there is no push service to ask.</exception>
    /// <exception cref="NotificationPermissionException">The user refused notifications.</exception>
    /// <exception cref="PushException">The system could not register; see <see cref="PushException.Failure"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<PushToken> RegisterForPushAsync(bool requestPermission = true, CancellationToken cancellationToken = default)
    {
        var service = await OnUi<PushService>(_ => Task.FromResult(PushOpenOrThrow()), cancellationToken, needsUi: true, caller: null).ConfigureAwait(true);
        var token = await service.RegisterAsync(requestPermission, cancellationToken).ConfigureAwait(false);
        await OnUi<bool>(_ =>
        {
            _pushToken = token;
            return Task.FromResult(true);
        }, CancellationToken.None, needsUi: true, caller: null).ConfigureAwait(true);
        return token;
    }

    /// <summary>Drops the registration: the token stops working and <see cref="PushToken"/> becomes null. A later <see cref="RegisterForPushAsync"/> gives a new one.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <exception cref="ShellUnavailableException">Not on a phone, or the app runs on stand-ins.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task UnregisterFromPushAsync(CancellationToken cancellationToken = default)
    {
        var service = await OnUi<PushService>(_ => Task.FromResult(PushOpenOrThrow()), cancellationToken, needsUi: true, caller: null).ConfigureAwait(true);
        await service.UnregisterAsync(cancellationToken).ConfigureAwait(false);
        await OnUi<bool>(_ =>
        {
            _pushToken = null;
            return Task.FromResult(true);
        }, CancellationToken.None, needsUi: true, caller: null).ConfigureAwait(true);
    }

    private PushService PushOpenOrThrow()
    {
        if (!OnPhone || IsSimulated)
        {
            throw new ShellUnavailableException("Push notifications", "an Android or iOS app running on the device or its simulator");
        }

        return _push ??= OpenPush();
    }

    // Opened on the UI thread. The service's events come from the system's threads, so they hop to the UI thread before they reach the app.
    private PushService OpenPush()
    {
        var service = PushService.Open(_host.Options.Push);
        service.ShowInForeground = _showPushInForeground;
        service.TokenChanged += t => _host.Post(() => DeliverPushToken(t));
        service.MessageReceived += m => _host.Post(() => PushReceived?.Invoke(m));
        service.MessageOpened += m => _host.Post(() => PushOpened?.Invoke(m));
        return service;
    }

    // What the service's handlers do, from any thread, for a test that has no phone.
    internal void RaisePushForTest(PushToken token, PushMessage received, PushMessage opened)
    {
        _host.Post(() => DeliverPushToken(token));
        _host.Post(() => PushReceived?.Invoke(received));
        _host.Post(() => PushOpened?.Invoke(opened));
    }

    internal void DeliverPushToken(PushToken token)
    {
        _pushToken = token;
        PushTokenChanged?.Invoke(token);
    }

    // At start, when the app asked for push in its options: a tap on a notification that started the app arrives as soon as the service is open.
    internal void OpenPushIfConfigured()
    {
        if (_host.Options.Push is null || IsSimulated)
        {
            return;
        }

        try
        {
            _ = PushOpenOrThrow();
        }
        catch (Exception e) when (e is PlatformException or ShellUnavailableException)
        {
            _host.ReportServiceFailure(e);
        }
    }
}
