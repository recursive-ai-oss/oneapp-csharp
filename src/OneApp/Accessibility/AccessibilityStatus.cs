namespace OneApp;

/// <summary>Whether an app offers its windows to assistive technology (screen readers, switch access) on the desktop's accessibility bus.</summary>
public enum AccessibilityMode : byte
{
    /// <summary>
    /// Offer the windows when the desktop says assistive technology is wanted (the accessibility bus's <c>IsEnabled</c> or
    /// <c>ScreenReaderEnabled</c> is true), and start doing so the moment it becomes true. Until then the app pays for one idle socket and nothing else.
    /// </summary>
    Auto,

    /// <summary>Offer the windows whenever an accessibility bus exists, whatever the desktop says.</summary>
    On,

    /// <summary>Never connect to the accessibility bus.</summary>
    Off,
}

/// <summary>Where the accessibility bridge is.</summary>
public enum AccessibilityState : byte
{
    /// <summary>The bridge is switched off by <see cref="AppOptions.Accessibility"/>.</summary>
    Off,

    /// <summary>Nothing has asked for assistive technology yet (on Linux: the desktop has not; on macOS: no client has connected); the bridge starts when one does.</summary>
    Waiting,

    /// <summary>Assistive technology can see the app's windows (on Linux the app is registered on the accessibility bus).</summary>
    Active,

    /// <summary>The bridge cannot run; <see cref="AccessibilityStatus.Reason"/> says why. The app itself is unaffected.</summary>
    Unavailable,
}

/// <summary>Why the accessibility bridge is not running.</summary>
public enum AccessibilityReason : byte
{
    /// <summary>Nothing is wrong (the bridge is active, or waiting for the desktop to ask for it).</summary>
    None,

    /// <summary>The app asked for <see cref="AccessibilityMode.Off"/>.</summary>
    Disabled,

    /// <summary>The platform has no accessibility bridge (it exists on Linux and macOS so far).</summary>
    UnsupportedPlatform,

    /// <summary>There is no session bus (<c>DBUS_SESSION_BUS_ADDRESS</c> is unset or unreachable).</summary>
    NoSessionBus,

    /// <summary>The session bus has no accessibility bus service (<c>org.a11y.Bus</c>): no AT-SPI on this desktop.</summary>
    NoAccessibilityBus,

    /// <summary>The desktop has not asked for assistive technology (only with <see cref="AccessibilityMode.Auto"/>).</summary>
    NotRequested,

    /// <summary>The accessibility bus refused the connection or the registration.</summary>
    ConnectionFailed,

    /// <summary>The accessibility bus went away after the app registered.</summary>
    ConnectionLost,
}

/// <summary>The state of an app's accessibility bridge and, when it is not running, why.</summary>
/// <param name="State">Where the bridge is.</param>
/// <param name="Reason">Why it is not active, or <see cref="AccessibilityReason.None"/>.</param>
/// <param name="Detail">A sentence naming the cause and the fix, or an empty string.</param>
public sealed record AccessibilityStatus(AccessibilityState State, AccessibilityReason Reason, string Detail)
{
    /// <summary>True when assistive technology can see the app's windows.</summary>
    public bool IsActive => State == AccessibilityState.Active;
}
