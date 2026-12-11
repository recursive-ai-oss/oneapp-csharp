using OneApp.Device;
using OnePlatform;
using PermissionDeniedException = OnePlatform.Shell.PermissionDeniedException;
using PlatformGeolocationException = OnePlatform.Shell.GeolocationException;
using ShellUnavailableException = OnePlatform.Shell.ShellUnavailableException;
using DeviceGeolocationException = OneApp.Device.GeolocationException;

namespace OneApp;

// The device's camera, position and "confirm it's you": the same calls the browser host offers, over OnePlatform's services.
public sealed partial class AppShell
{
    private IDeviceBackend? _device;

    // Tests and the stand-ins give their own backend; otherwise the platform's.
    internal IDeviceBackend DeviceBackend
    {
        get => _device ??= new PlatformDeviceBackend(this);
        set => _device = value;
    }

    /// <summary>True where the platform has a location service the app can ask: Android, iOS, macOS and Linux (through GeoClue). Windows has none yet.</summary>
    public static bool HasGeolocation => OnePlatform.Shell.Geolocation.IsSupported;

    /// <summary>
    /// Asks where the device is, as the Geolocation API's <c>getCurrentPosition</c> does: the first fix no older than
    /// <see cref="GeolocationOptions.MaximumAge"/>. The first request asks the user to allow it (Android, iOS, macOS) or the location service does (Linux).
    /// </summary>
    /// <param name="options">Accuracy, timeout and cache age; null for the defaults.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The position. Completes on the UI thread.</returns>
    /// <exception cref="OneApp.Device.GeolocationException">The user refused (<see cref="GeolocationError.PermissionDenied"/>), the system has no fix, or none came in time.</exception>
    /// <exception cref="DeviceUnavailableException">The platform has no location service, or the app runs on stand-ins.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<GeoPosition> GetPositionAsync(GeolocationOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return OnUi(ct => DeviceBackend.GetPosition(options ?? new GeolocationOptions(), ct), cancellationToken, needsUi: true, caller: null);
    }

    /// <summary>
    /// Follows the device's position as the Geolocation API's <c>watchPosition</c> does: <paramref name="onPosition"/> runs on the UI thread for each fix
    /// until the returned handle is disposed.
    /// </summary>
    /// <param name="onPosition">Called with each new fix.</param>
    /// <param name="onError">Called when the watch cannot go on (permission refused, no service); the watch has ended then. Null ignores errors.</param>
    /// <param name="options">Accuracy; null for the defaults. The timeout and cache age do not apply to a watch.</param>
    /// <returns>A handle; dispose it to stop the updates (and the device's location hardware).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="onPosition"/> is null.</exception>
    public IDisposable WatchPosition(Action<GeoPosition> onPosition, Action<Exception>? onError = null, GeolocationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(onPosition);
        var stopped = false;
        var inner = DeviceBackend.Watch(options ?? new GeolocationOptions(),
            p => _host.Post(() =>
            {
                if (!stopped)
                {
                    onPosition(p);
                }
            }),
            e => _host.Post(() =>
            {
                if (!stopped)
                {
                    onError?.Invoke(e);
                }
            }));
        return new Stop(() =>
        {
            stopped = true;
            inner.Dispose();
        });
    }

    /// <summary>True where "confirm it's you" can work: a phone with a fingerprint, face or screen lock set up, or a Mac with Touch ID or a password. Linux and Windows give <see cref="UserPresenceResult.NotAvailable"/> for now.</summary>
    /// <param name="options">The same options you would confirm with; null for biometrics only.</param>
    /// <returns><see cref="UserPresenceResult.Success"/> when a confirmation can be asked, else why not (<see cref="UserPresenceResult.NotEnrolled"/>, <see cref="UserPresenceResult.NotAvailable"/>, <see cref="UserPresenceResult.LockedOut"/>).</returns>
    public Task<UserPresenceResult> CanConfirmPresenceAsync(UserPresenceOptions? options = null) =>
        Task.FromResult(DeviceBackend.CanConfirm(options ?? new UserPresenceOptions()));

    /// <summary>
    /// Asks the user to prove they are there with the system's own prompt (fingerprint, face, or the device passcode when
    /// <see cref="UserPresenceOptions.AllowDeviceCredential"/> is set). The app learns only the outcome.
    /// </summary>
    /// <param name="reason">Why, in words the prompt shows ("Confirm to show your notes"). Not empty.</param>
    /// <param name="options">Title, passcode fallback and cancel text; null for the defaults.</param>
    /// <param name="cancellationToken">Closes the prompt where the system allows it.</param>
    /// <returns>The outcome. A failed attempt is not an outcome: the system's prompt lets the user retry or cancel. Completes on the UI thread.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is empty.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<UserPresenceResult> ConfirmPresenceAsync(string reason, UserPresenceOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        cancellationToken.ThrowIfCancellationRequested();
        return OnUi(ct => DeviceBackend.Confirm(reason, options ?? new UserPresenceOptions(), ct), cancellationToken, needsUi: true, caller: null);
    }

    /// <summary>
    /// Takes a photo or records a clip with the device's camera, through the system's camera screen. On Android and iOS this is the same screen a page's
    /// <c>&lt;input type="file" capture&gt;</c> opens. Desktops have no such screen yet: use a file picker there.
    /// </summary>
    /// <param name="options">Photo or video, which camera, length; null for a photo from the back camera.</param>
    /// <param name="cancellationToken">Stops waiting. The camera screen stays until the user closes it, and its result is dropped.</param>
    /// <returns>The picture or clip, or null when the user backed out. Dispose it when done: it is deleted then unless <see cref="CaptureOptions.SaveToLibrary"/> is set.</returns>
    /// <exception cref="DevicePermissionDeniedException">The user refused the camera (or a policy forbids it).</exception>
    /// <exception cref="DeviceUnavailableException">The device has no camera (a simulator), the platform has no camera screen, or the app runs on stand-ins.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<AppFile?> CaptureAsync(CaptureOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return OnUi<AppFile?>(ct => DeviceBackend.Capture(options ?? new CaptureOptions(), ct), cancellationToken, discard: f => f?.Dispose(), needsUi: true, caller: null);
    }

    private sealed class Stop(Action stop) : IDisposable
    {
        private Action? _stop = stop;

        public void Dispose() => Interlocked.Exchange(ref _stop, null)?.Invoke();
    }

    internal interface IDeviceBackend
    {
        Task<GeoPosition> GetPosition(GeolocationOptions options, CancellationToken cancellationToken);

        IDisposable Watch(GeolocationOptions options, Action<GeoPosition> position, Action<Exception> error);

        UserPresenceResult CanConfirm(UserPresenceOptions options);

        Task<UserPresenceResult> Confirm(string reason, UserPresenceOptions options, CancellationToken cancellationToken);

        Task<AppFile?> Capture(CaptureOptions options, CancellationToken cancellationToken);
    }

    private sealed class PlatformDeviceBackend(AppShell shell) : IDeviceBackend
    {
        public async Task<GeoPosition> GetPosition(GeolocationOptions options, CancellationToken cancellationToken)
        {
            Stand("Geolocation");
            try
            {
                return Map(await OnePlatform.Shell.Geolocation.GetCurrentAsync(Map(options), cancellationToken).ConfigureAwait(false));
            }
            catch (Exception e) when (e is PlatformException or PlatformGeolocationException)
            {
                throw Translate("Geolocation", e);
            }
        }

        public IDisposable Watch(GeolocationOptions options, Action<GeoPosition> position, Action<Exception> error)
        {
            Stand("Geolocation");
            return OnePlatform.Shell.Geolocation.Watch(p => position(Map(p)), e => error(Translate("Geolocation", e)), Map(options));
        }

        public UserPresenceResult CanConfirm(UserPresenceOptions options) =>
            shell.IsSimulated ? UserPresenceResult.NotAvailable : Map(OnePlatform.Shell.UserPresence.CanConfirm(Map(options)));

        public async Task<UserPresenceResult> Confirm(string reason, UserPresenceOptions options, CancellationToken cancellationToken)
        {
            Stand("Confirming the user");
            try
            {
                return Map(await OnePlatform.Shell.UserPresence.ConfirmAsync(reason, Map(options), cancellationToken).ConfigureAwait(false));
            }
            catch (Exception e) when (e is PlatformException)
            {
                throw Translate("Confirming the user", e);
            }
        }

        public async Task<AppFile?> Capture(CaptureOptions options, CancellationToken cancellationToken)
        {
            Stand("The camera");
            if (!OnPhone)
            {
                throw new DeviceUnavailableException("Camera", "The camera screen exists on phones and tablets only; on a desktop let the user pick a photo with PickFilesAsync.");
            }

            try
            {
                var picked = await shell.Mobile.CaptureAsync(new OnePlatform.Shell.CaptureOptions
                {
                    Kind = options.Kind == OneApp.Device.CaptureKind.Video ? OnePlatform.Shell.CaptureKind.Video : OnePlatform.Shell.CaptureKind.Photo,
                    MaxDuration = options.MaxDuration,
                    FrontCamera = options.FrontCamera,
                    SaveToLibrary = options.SaveToLibrary,
                }, cancellationToken).ConfigureAwait(false);
                return picked is null ? null : new AppFile(picked);
            }
            catch (Exception e) when (e is PlatformException)
            {
                throw Translate("The camera", e);
            }
        }

        // The stand-ins have no sensors; the harness-driven tests give a backend of their own.
        private void Stand(string service)
        {
            if (shell.IsSimulated)
            {
                throw new DeviceUnavailableException(service, service + " is not available: this app runs on stand-ins, which have no sensors.");
            }
        }

        private static Exception Translate(string service, Exception e) => e switch
        {
            PlatformGeolocationException g => new DeviceGeolocationException((GeolocationError)(int)g.Code, g.Message),
            PermissionDeniedException p when p.Permission == PermissionKind.Location => new DeviceGeolocationException(GeolocationError.PermissionDenied, p.Message),
            PermissionDeniedException p => new DevicePermissionDeniedException(service, p.Message, p),
            ShellUnavailableException or MobileCapabilityException => new DeviceUnavailableException(service, e.Message, e),
            _ => e,
        };

        private static OnePlatform.Shell.GeolocationOptions Map(GeolocationOptions o) => new()
        {
            EnableHighAccuracy = o.EnableHighAccuracy,
            Timeout = o.Timeout,
            MaximumAge = o.MaximumAge,
            DesktopId = o.DesktopId,
        };

        private static GeoPosition Map(OnePlatform.Shell.GeoPosition p) =>
            new(p.Latitude, p.Longitude, p.Accuracy, p.Altitude, p.AltitudeAccuracy, p.Heading, p.Speed, p.Timestamp);

        private static OnePlatform.Shell.UserPresenceOptions Map(UserPresenceOptions o) => new()
        {
            Title = o.Title,
            AllowDeviceCredential = o.AllowDeviceCredential,
            CancelLabel = o.CancelLabel,
        };

        private static UserPresenceResult Map(OnePlatform.Shell.UserPresenceResult r) => (UserPresenceResult)(int)r;
    }
}
