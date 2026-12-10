namespace OneApp;

/// <summary>Which colour scheme an app or a window shows: the system's, or one the user (or the app's own setting) chose.</summary>
public enum ColorSchemePreference
{
    /// <summary>Follow the operating system's setting (<c>prefers-color-scheme</c> matches what the system says, and changes with it).</summary>
    System,

    /// <summary><c>prefers-color-scheme: light</c> whatever the system says.</summary>
    Light,

    /// <summary><c>prefers-color-scheme: dark</c> whatever the system says.</summary>
    Dark,
}
