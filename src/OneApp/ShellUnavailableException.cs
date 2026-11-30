namespace OneApp;

/// <summary>
/// A desktop service of <see cref="AppShell"/> the operating system will not give this app as it is: a permission the user has not granted, or a
/// requirement the app's packaging does not meet. The message says what to do; nothing is skipped silently.
/// </summary>
public sealed class ShellUnavailableException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="service">The service that is not available, such as <c>Notifications</c>.</param>
    /// <param name="requirement">What is missing, such as <c>permission to show notifications (System Settings, Notifications)</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public ShellUnavailableException(string service, string requirement)
        : base($"{service} is not available: {requirement}.")
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(requirement);
        Service = service;
        Requirement = requirement;
    }

    /// <summary>The service that is not available.</summary>
    public string Service { get; }

    /// <summary>What is missing.</summary>
    public string Requirement { get; }
}
