using System.Globalization;
using System.Runtime.Versioning;
using OneApp.Device;

namespace OneApp.Browser;

// Position, camera and "confirm it's you" in the browser, through the web platform's own APIs. The calls and types are the ones AppShell offers
// natively, so a component written once runs in both.
public static partial class BrowserHost
{
    private const char Separator = '\u001f';

    /// <summary>
    /// Asks where the device is with <c>navigator.geolocation.getCurrentPosition</c>. The browser asks the user the first time, and only
    /// serves a secure context (https or localhost).
    /// </summary>
    /// <param name="options">Accuracy, timeout and cache age; null for the defaults. <see cref="GeolocationOptions.DesktopId"/> does not apply.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The position.</returns>
    /// <exception cref="OneApp.Device.GeolocationException">The user refused (<see cref="GeolocationError.PermissionDenied"/>), no fix exists, or none came in time.</exception>
    /// <exception cref="DeviceUnavailableException">The page has no geolocation.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    [SupportedOSPlatform("browser")]
    public static async Task<GeoPosition> GetPositionAsync(GeolocationOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        options ??= new GeolocationOptions();
        var answer = await Internal.Interop.GeoCurrent(options.EnableHighAccuracy, Millis(options.Timeout), Millis(options.MaximumAge)).WaitAsync(cancellationToken).ConfigureAwait(true);
        return ParseOrThrow(answer);
    }

    /// <summary>Follows the position with <c>watchPosition</c>: <paramref name="onPosition"/> runs for each fix until the returned handle is disposed.</summary>
    /// <param name="onPosition">Called with each new fix.</param>
    /// <param name="onError">Called with a <see cref="OneApp.Device.GeolocationException"/> when the browser reports an error (a refused permission ends the watch; a lost fix does not). Null ignores errors.</param>
    /// <param name="options">Accuracy and cache age; null for the defaults.</param>
    /// <returns>A handle; dispose it to stop.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="onPosition"/> is null.</exception>
    [SupportedOSPlatform("browser")]
    public static IDisposable WatchPosition(Action<GeoPosition> onPosition, Action<Exception>? onError = null, GeolocationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(onPosition);
        options ??= new GeolocationOptions();
        var watch = new Watch();
        watch.Id = Internal.Interop.GeoWatch(options.EnableHighAccuracy, Millis(options.MaximumAge), answer =>
        {
            if (watch.Stopped)
            {
                return;
            }

            try
            {
                onPosition(ParseOrThrow(answer));
            }
            catch (Exception e) when (e is GeolocationException or DeviceUnavailableException)
            {
                onError?.Invoke(e);
            }
        });
        return watch;
    }

    /// <summary>
    /// Opens the camera the way a file input with <c>capture</c> does: on a phone the camera screen, on a desktop browser the file chooser. The
    /// browser only allows it from a click or key press, so call this from the handler of one.
    /// </summary>
    /// <param name="options">Photo or video and which camera; null for a photo from the back camera. The duration and library options do not apply.</param>
    /// <param name="cancellationToken">Stops waiting; the browser's screen stays until the person closes it and its result is dropped.</param>
    /// <returns>The file, read into memory (a long video is large), or null when the person backed out.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    [SupportedOSPlatform("browser")]
    public static async Task<DeviceFile?> CaptureAsync(CaptureOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        options ??= new CaptureOptions();
        var answer = await Internal.Interop.CaptureFile(options.Kind == CaptureKind.Video, options.FrontCamera).WaitAsync(cancellationToken).ConfigureAwait(true);
        if (answer.Length == 0)
        {
            return null;
        }

        var parts = answer.Split(Separator);
        if (parts.Length != 4 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            throw new DeviceUnavailableException("Camera", "The browser gave an answer the host does not understand.");
        }

        return new BrowserFile(parts[1], parts[2], Internal.Interop.TakeCapture(id));
    }

    /// <summary>
    /// Whether the browser can verify the user: it has a platform authenticator (Windows Hello, Touch ID, the phone's screen lock) and the page is
    /// in a secure context.
    /// </summary>
    /// <param name="options">Unused in the browser; the same parameter as the native call.</param>
    /// <returns><see cref="UserPresenceResult.Success"/> when a confirmation can be asked, else <see cref="UserPresenceResult.NotAvailable"/>.</returns>
    [SupportedOSPlatform("browser")]
    public static async Task<UserPresenceResult> CanConfirmPresenceAsync(UserPresenceOptions? options = null)
    {
        _ = options;
        return await Internal.Interop.PresenceAvailable().ConfigureAwait(true) == "success" ? UserPresenceResult.Success : UserPresenceResult.NotAvailable;
    }

    /// <summary>
    /// Asks the user to prove they are there with the browser's WebAuthn prompt, requiring user verification by a platform authenticator. It makes a
    /// credential nothing keeps or trusts; only the verification is used. The browser says nothing about why a prompt was dismissed, so a refusal
    /// and a back-out are both <see cref="UserPresenceResult.Cancelled"/>.
    /// </summary>
    /// <param name="reason">Why, in words the prompt can show. Not empty.</param>
    /// <param name="options"><see cref="UserPresenceOptions.Title"/> names the page in the prompt; the other options do not apply.</param>
    /// <param name="cancellationToken">Stops waiting; the browser's prompt stays until the person closes it.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is empty.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    [SupportedOSPlatform("browser")]
    public static async Task<UserPresenceResult> ConfirmPresenceAsync(string reason, UserPresenceOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        cancellationToken.ThrowIfCancellationRequested();
        var answer = await Internal.Interop.PresenceConfirm(reason, options?.Title ?? "").WaitAsync(cancellationToken).ConfigureAwait(true);
        return answer switch
        {
            "success" => UserPresenceResult.Success,
            "cancelled" => UserPresenceResult.Cancelled,
            _ => UserPresenceResult.NotAvailable,
        };
    }

    // A negative number tells the bridge there is no limit (a watch); the Geolocation API's own cap is the largest unsigned long.
    private static double Millis(TimeSpan span) => span == System.Threading.Timeout.InfiniteTimeSpan ? -1 : Math.Clamp(span.TotalMilliseconds, 0, uint.MaxValue);

    internal static GeoPosition ParseOrThrow(string answer)
    {
        var parts = answer.Split(Separator);
        if (parts.Length == 3 && parts[0] == "E")
        {
            var message = parts[2].Length > 0 ? parts[2] : "The browser could not give a position.";
            throw parts[1] switch
            {
                "0" => new DeviceUnavailableException("Geolocation", "Geolocation is not available: this page has no navigator.geolocation (an insecure context, or a browser without it)."),
                "1" => new GeolocationException(GeolocationError.PermissionDenied, message),
                "3" => new GeolocationException(GeolocationError.Timeout, message),
                _ => new GeolocationException(GeolocationError.PositionUnavailable, message),
            };
        }

        if (parts.Length != 8 || !TryNumber(parts[0], out var lat) || !TryNumber(parts[1], out var lon) || !TryNumber(parts[7], out var ms)
            || lat is < -90 or > 90 || lon is < -180 or > 180 || ms < 0 || ms > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds())
        {
            throw new GeolocationException(GeolocationError.PositionUnavailable, "The browser gave a position the host could not read.");
        }

        TryNumber(parts[2], out var accuracy);
        return new GeoPosition(lat, lon, accuracy is >= 0 ? accuracy : 0, Optional(parts[3]), Optional(parts[4]), Optional(parts[5]), Optional(parts[6]), DateTimeOffset.FromUnixTimeMilliseconds((long)ms));
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private static double? Optional(string text) => TryNumber(text, out var v) ? v : null;

    [SupportedOSPlatform("browser")]
    private sealed class Watch : IDisposable
    {
        public int Id;
        public bool Stopped;

        public void Dispose()
        {
            if (!Stopped)
            {
                Stopped = true;
                if (Id != 0)
                {
                    Internal.Interop.GeoClear(Id);
                }
            }
        }
    }

    private sealed class BrowserFile(string name, string type, byte[] bytes) : DeviceFile
    {
        private bool _disposed;

        public override string Name => name;

        public override long? Length => bytes.Length;

        public override string? MimeType => type.Length > 0 ? type : null;

        public override Stream OpenRead()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return new MemoryStream(bytes, writable: false);
        }

        public override void Dispose()
        {
            _disposed = true;
            base.Dispose();
        }
    }
}
