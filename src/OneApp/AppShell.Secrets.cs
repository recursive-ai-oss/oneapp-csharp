using OnePlatform.Shell;

namespace OneApp;

// Secret storage and opening files with the system. Both are thin: OnePlatform's SecretStore and FileOpener do the work, and a headless app on
// stand-ins (IsSimulated) keeps secrets in memory and records open and reveal requests for the harness instead of touching the desktop.
public sealed partial class AppShell
{
    /// <summary>
    /// Whether this system has a secret store the app can try: false in the browser and for a headless app that has no store, true otherwise. A
    /// stand-in shell (<see cref="IsSimulated"/>) always has one, kept in memory. True does not promise one is running; see <see cref="SecretsAvailableAsync"/>.
    /// </summary>
    public bool SecretsSupported => IsSimulated || SecretStore.IsSupported;

    /// <summary>Whether a secret store answers right now (a Secret Service on the session bus, the Keychain, Credential Manager, the Android Keystore). Never throws for a missing store.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>True when <see cref="SetSecretAsync(string, string, string, CancellationToken)"/> can be tried.</returns>
    public Task<bool> SecretsAvailableAsync(CancellationToken cancellationToken = default) =>
        IsSimulated ? Task.FromResult(true) : OnUi(ct => SecretStore.IsAvailableAsync(ct), cancellationToken, caller: null);

    /// <summary>Stores a text secret, such as a sign-in token, for the current user, encrypted at rest by the operating system. It replaces the one with the same service and account.</summary>
    /// <param name="service">What the secret is for: the app's name or a host name. Not empty, no NUL characters.</param>
    /// <param name="account">The user or key within the service. Not empty, no NUL characters.</param>
    /// <param name="secret">The text, kept as UTF-8.</param>
    /// <param name="cancellationToken">Cancels waiting for the user (the Linux unlock prompt).</param>
    /// <exception cref="ArgumentException">A name is empty or contains NUL.</exception>
    /// <exception cref="ShellUnavailableException">There is no secret store (see <see cref="SecretsAvailableAsync"/>).</exception>
    /// <exception cref="SecretStoreException">The user or the store refused (<see cref="SecretStoreException.Failure"/> says which), or the secret is too large (Windows keeps at most 2560 bytes).</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task SetSecretAsync(string service, string account, string secret, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(secret);
        return SetSecretAsync(service, account, (ReadOnlyMemory<byte>)System.Text.Encoding.UTF8.GetBytes(secret), cancellationToken);
    }

    /// <summary>Stores a binary secret, replacing the one with the same service and account.</summary>
    /// <param name="service">What the secret is for. Not empty, no NUL characters.</param>
    /// <param name="account">The user or key within the service. Not empty, no NUL characters.</param>
    /// <param name="secret">The bytes. The caller's copy is not cleared.</param>
    /// <param name="cancellationToken">Cancels waiting for the user.</param>
    /// <exception cref="ArgumentException">A name is empty or contains NUL.</exception>
    /// <exception cref="ShellUnavailableException">There is no secret store.</exception>
    /// <exception cref="SecretStoreException">The user or the store refused, or the secret is too large.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task SetSecretAsync(string service, string account, ReadOnlyMemory<byte> secret, CancellationToken cancellationToken = default)
    {
        CheckName(service, nameof(service));
        CheckName(account, nameof(account));
        if (IsSimulated)
        {
            Simulation.SetSecret(service, account, secret.ToArray());
            return Task.CompletedTask;
        }

        var copy = secret.ToArray();
        return OnUi<int>(async ct =>
        {
            await SecretStore.SetAsync(service, account, copy, ct).ConfigureAwait(false);
            return 0;
        }, cancellationToken, caller: null);
    }

    /// <summary>Reads a secret as text.</summary>
    /// <param name="service">The service the secret was stored under.</param>
    /// <param name="account">The account the secret was stored under.</param>
    /// <param name="cancellationToken">Cancels waiting for the user.</param>
    /// <returns>The text, or null when nothing is stored under this service and account.</returns>
    /// <exception cref="ArgumentException">A name is empty or contains NUL.</exception>
    /// <exception cref="ShellUnavailableException">There is no secret store.</exception>
    /// <exception cref="SecretStoreException">The user or the store refused, or the stored bytes are not UTF-8 text.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<string?> GetSecretAsync(string service, string account, CancellationToken cancellationToken = default)
    {
        CheckName(service, nameof(service));
        CheckName(account, nameof(account));
        if (IsSimulated)
        {
            try
            {
                return Task.FromResult(Simulation.GetSecret(service, account) is { } bytes ? new System.Text.UTF8Encoding(false, true).GetString(bytes) : null);
            }
            catch (System.Text.DecoderFallbackException e)
            {
                return Task.FromException<string?>(new SecretStoreException(SecretStoreFailure.Failed, "The stored secret is not UTF-8 text; read it with GetSecretBytesAsync.", e));
            }
        }

        return OnUi<string?>(ct => SecretStore.GetStringAsync(service, account, ct), cancellationToken, caller: null);
    }

    /// <summary>Reads a secret as bytes.</summary>
    /// <param name="service">The service the secret was stored under.</param>
    /// <param name="account">The account the secret was stored under.</param>
    /// <param name="cancellationToken">Cancels waiting for the user.</param>
    /// <returns>A new array the caller may clear after use, or null when nothing is stored under this service and account.</returns>
    /// <exception cref="ArgumentException">A name is empty or contains NUL.</exception>
    /// <exception cref="ShellUnavailableException">There is no secret store.</exception>
    /// <exception cref="SecretStoreException">The user or the store refused.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<byte[]?> GetSecretBytesAsync(string service, string account, CancellationToken cancellationToken = default)
    {
        CheckName(service, nameof(service));
        CheckName(account, nameof(account));
        return IsSimulated
            ? Task.FromResult(Simulation.GetSecret(service, account))
            : OnUi<byte[]?>(ct => SecretStore.GetAsync(service, account, ct), cancellationToken, caller: null);
    }

    /// <summary>Deletes a secret.</summary>
    /// <param name="service">The service the secret was stored under.</param>
    /// <param name="account">The account the secret was stored under.</param>
    /// <param name="cancellationToken">Cancels waiting for the user.</param>
    /// <returns>True when a secret was there and is gone; false when there was none.</returns>
    /// <exception cref="ArgumentException">A name is empty or contains NUL.</exception>
    /// <exception cref="ShellUnavailableException">There is no secret store.</exception>
    /// <exception cref="SecretStoreException">The user or the store refused.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<bool> DeleteSecretAsync(string service, string account, CancellationToken cancellationToken = default)
    {
        CheckName(service, nameof(service));
        CheckName(account, nameof(account));
        return IsSimulated
            ? Task.FromResult(Simulation.DeleteSecret(service, account))
            : OnUi<bool>(ct => SecretStore.DeleteAsync(service, account, ct), cancellationToken, caller: null);
    }

    // OnePlatform checks names too; checking here keeps a bad name an ArgumentException thrown by the call, also on stand-ins.
    private static void CheckName(string name, string parameter)
    {
        ArgumentNullException.ThrowIfNull(name, parameter);
        if (name.Length == 0 || name.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A secret's " + parameter + " name must not be empty or contain NUL characters.", parameter);
        }
    }

    /// <summary>Whether the system can open and reveal files for the app: true on Windows, macOS and Linux desktops, false on a phone and in the browser. Stand-ins (<see cref="IsSimulated"/>) always can.</summary>
    public bool CanOpenFiles => IsSimulated || FileOpener.IsSupported;

    /// <summary>Opens a file or folder with the system's default handler for it (the default application; the file manager for a folder).</summary>
    /// <param name="path">An existing file or folder. A relative path is taken from the current directory.</param>
    /// <param name="cancellationToken">Cancels waiting for the system's answer; a handler already started is not stopped.</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or contains NUL.</exception>
    /// <exception cref="FileNotFoundException">There is no file or folder at the path.</exception>
    /// <exception cref="ShellUnavailableException">No handler, file manager or portal answers, or this is a phone or the browser (see <see cref="CanOpenFiles"/>).</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <remarks>Opening runs whatever program the system maps to the file, so open files the user chose or the app made, not paths taken from untrusted text.</remarks>
    public Task OpenPathAsync(string path, CancellationToken cancellationToken = default) => FileRequestAsync("open", path, cancellationToken);

    /// <summary>Shows a file or folder selected in the system's file manager (Explorer, Finder, or the desktop's own).</summary>
    /// <param name="path">An existing file or folder. A relative path is taken from the current directory.</param>
    /// <param name="cancellationToken">Cancels waiting for the system's answer.</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or contains NUL.</exception>
    /// <exception cref="FileNotFoundException">There is no file or folder at the path.</exception>
    /// <exception cref="ShellUnavailableException">The system has no file manager to ask, or this is a phone or the browser.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task RevealPathAsync(string path, CancellationToken cancellationToken = default) => FileRequestAsync("reveal", path, cancellationToken);

    private Task FileRequestAsync(string action, string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A path must not contain NUL characters.", nameof(path));
        }

        if (IsSimulated)
        {
            // The same checks the system's opener makes, so a test sees the failures a person would.
            var full = Path.GetFullPath(path);
            if (!File.Exists(full) && !Directory.Exists(full))
            {
                return Task.FromException(new FileNotFoundException("There is no file or folder at this path.", full));
            }

            Simulation.RecordFileRequest(action, full);
            return Task.CompletedTask;
        }

        return OnUi<int>(async ct =>
        {
            await (action == "open" ? FileOpener.OpenAsync(path, ct) : FileOpener.RevealAsync(path, ct)).ConfigureAwait(false);
            return 0;
        }, cancellationToken, caller: action == "open" ? "OpenPath" : "RevealPath");
    }

    /// <summary>For the harness: whether a secret exists and its length in bytes. The value is never read out of this method's result.</summary>
    internal (bool Present, int Length) PeekSecret(string service, string account)
    {
        CheckName(service, nameof(service));
        CheckName(account, nameof(account));
        if (IsSimulated)
        {
            return Simulation.GetSecret(service, account) is { } b ? (true, b.Length) : (false, 0);
        }

        var bytes = Task.Run(() => SecretStore.GetAsync(service, account)).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        if (bytes is null)
        {
            return (false, 0);
        }

        var length = bytes.Length;
        Array.Clear(bytes);
        return (true, length);
    }
}
