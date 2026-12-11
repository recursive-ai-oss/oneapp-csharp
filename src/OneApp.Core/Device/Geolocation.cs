namespace OneApp.Device;

/// <summary>
/// A position fix, shaped like the Geolocation API's <c>GeolocationCoordinates</c> plus its timestamp. The same type on a desktop, a phone and in
/// the browser.
/// </summary>
/// <param name="Latitude">Degrees north, -90 to 90 (WGS 84).</param>
/// <param name="Longitude">Degrees east, -180 to 180 (WGS 84).</param>
/// <param name="Accuracy">The radius of the 68% confidence circle around the position, in metres; 0 when the system gave none.</param>
/// <param name="Altitude">Metres above the WGS 84 ellipsoid, or null when unknown.</param>
/// <param name="AltitudeAccuracy">Metres, or null when unknown.</param>
/// <param name="Heading">Degrees clockwise from true north, 0 to 360, or null when unknown or not moving.</param>
/// <param name="Speed">Metres per second, or null when unknown.</param>
/// <param name="Timestamp">When the system took the fix.</param>
public readonly record struct GeoPosition(
    double Latitude,
    double Longitude,
    double Accuracy,
    double? Altitude,
    double? AltitudeAccuracy,
    double? Heading,
    double? Speed,
    DateTimeOffset Timestamp);

/// <summary>Options for one position request or a watch, named as in the Geolocation API's <c>PositionOptions</c>.</summary>
public sealed class GeolocationOptions
{
    /// <summary>Asks for the best fix the device can give (GPS where there is one), at the cost of power and time. Default false.</summary>
    public bool EnableHighAccuracy { get; init; }

    /// <summary>How long a position request waits for a fix before it fails with <see cref="GeolocationError.Timeout"/>. Default 30 seconds. Ignored by a watch.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The oldest cached fix a position request accepts. Zero (the default) asks for a fresh one.</summary>
    public TimeSpan MaximumAge { get; init; }

    /// <summary>On Linux, the desktop file id the location service shows the user when it asks them to allow the app; ignored elsewhere. Defaults to the executable's name.</summary>
    public string? DesktopId { get; init; }
}

/// <summary>Why a position could not be had; the numbers are the Geolocation API's <c>GeolocationPositionError</c> codes.</summary>
public enum GeolocationError
{
    /// <summary>The user, or a policy on the device, does not allow this app to know where it is.</summary>
    PermissionDenied = 1,

    /// <summary>The system has no fix: no provider, no signal, or location services are off.</summary>
    PositionUnavailable = 2,

    /// <summary>No fix arrived within <see cref="GeolocationOptions.Timeout"/>.</summary>
    Timeout = 3,
}

/// <summary>A position request failed. Where the device has no location service at all the exception is <see cref="DeviceUnavailableException"/> instead.</summary>
public sealed class GeolocationException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="code">Why.</param>
    /// <param name="message">What happened, in words for the developer.</param>
    public GeolocationException(GeolocationError code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>Why the request failed.</summary>
    public GeolocationError Code { get; }
}

/// <summary>
/// A service this device or browser does not have: no camera, no location service, no screen lock to confirm with. A subclass,
/// <see cref="DevicePermissionDeniedException"/>, says the user or a policy refused it.
/// </summary>
public class DeviceUnavailableException : InvalidOperationException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="service">The service, in a word ("Camera").</param>
    /// <param name="message">What is missing and what to do, as a whole sentence that names the service.</param>
    /// <param name="inner">The system's own error, when there is one.</param>
    public DeviceUnavailableException(string service, string message, Exception? inner = null)
        : base(message, inner)
    {
        Service = service;
    }

    /// <summary>The service that is not available.</summary>
    public string Service { get; }
}

/// <summary>The user, or a policy on the device, has not allowed the app to use a service. Only the user can turn it on, in the system's or the browser's settings.</summary>
public sealed class DevicePermissionDeniedException : DeviceUnavailableException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="service">The service, in a word ("Camera").</param>
    /// <param name="message">What was refused.</param>
    /// <param name="inner">The system's own error, when there is one.</param>
    public DevicePermissionDeniedException(string service, string message, Exception? inner = null)
        : base(service, message, inner)
    {
    }
}
