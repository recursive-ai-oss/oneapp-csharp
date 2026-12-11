namespace OneApp.Device;

/// <summary>What the camera records.</summary>
public enum CaptureKind
{
    /// <summary>A still picture.</summary>
    Photo,

    /// <summary>A video clip.</summary>
    Video,
}

/// <summary>Options for a camera capture, following HTML Media Capture's <c>capture</c> attribute.</summary>
public sealed class CaptureOptions
{
    /// <summary>Photo (the default) or video.</summary>
    public CaptureKind Kind { get; init; }

    /// <summary>Prefers the camera that faces the user (<c>capture="user"</c>) over the one that faces away (<c>capture="environment"</c>, the default). A device with one camera uses it.</summary>
    public bool FrontCamera { get; init; }

    /// <summary>The longest a video may run, where the system lets the app say; null for the system's choice. Ignored for photos and in the browser.</summary>
    public TimeSpan? MaxDuration { get; init; }

    /// <summary>Keeps the picture in the user's photo library too, where the system has one (phones). The file you get stays valid either way. Default false.</summary>
    public bool SaveToLibrary { get; init; }
}

/// <summary>
/// A file the app is given and reads through a stream: a photo from the camera, a picked document. <c>OneApp.AppFile</c> is the native
/// one; the browser gives its own. Dispose it when done: a captured picture is deleted then, unless it was saved to the library.
/// </summary>
public abstract class DeviceFile : IDisposable
{
    /// <summary>The file's name, with no folders.</summary>
    public abstract string Name { get; }

    /// <summary>The size in bytes, or null when the system does not say.</summary>
    public abstract long? Length { get; }

    /// <summary>The media type (<c>image/jpeg</c>), or null when unknown.</summary>
    public abstract string? MimeType { get; }

    /// <summary>Opens the content for reading, from the start. Each call gives a new stream the caller disposes.</summary>
    /// <exception cref="ObjectDisposedException">The file has been disposed.</exception>
    public abstract Stream OpenRead();

    /// <summary>Releases the file; see the type's remarks for what that deletes.</summary>
    public virtual void Dispose()
    {
        GC.SuppressFinalize(this);
    }
}

/// <summary>The answer of a "confirm it's you" request. It is a yes-or-no answer to the app, never the user's biometric data.</summary>
public enum UserPresenceResult
{
    /// <summary>The user confirmed with a fingerprint, face, screen lock or security key.</summary>
    Success,

    /// <summary>The user backed out, or the system or browser refused the prompt.</summary>
    Cancelled,

    /// <summary>The device can do it but the user has set nothing up (no fingerprint, face or screen lock).</summary>
    NotEnrolled,

    /// <summary>This device or browser has no way to ask.</summary>
    NotAvailable,

    /// <summary>Too many failed attempts; the system blocks the check for a while.</summary>
    LockedOut,
}

/// <summary>Options for a "confirm it's you" request.</summary>
public sealed class UserPresenceOptions
{
    /// <summary>A title for the system prompt; null for the system's own.</summary>
    public string? Title { get; init; }

    /// <summary>Accepts the device's passcode, PIN or password as well as a fingerprint or face. Default false (biometrics only on phones).</summary>
    public bool AllowDeviceCredential { get; init; }

    /// <summary>The text of the prompt's cancel button, where the system lets the app set it.</summary>
    public string? CancelLabel { get; init; }
}
