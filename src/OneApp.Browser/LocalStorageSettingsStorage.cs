using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using OneApp.Settings;

namespace OneApp.Browser;

/// <summary>
/// Settings kept in the browser's <c>localStorage</c>, one item per document, under a key made from the app's id so apps on one site do not meet.
/// A write replaces the item in one step. The browser may refuse (private windows, a full quota, blocked storage): that surfaces as an
/// <see cref="IOException"/>, which <see cref="SettingsStore{T}"/> reports through <c>SaveFailed</c>.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed class LocalStorageSettingsStorage : ISettingsStorage
{
    private readonly string _prefix;

    /// <summary>Uses <c>localStorage</c> under an app id.</summary>
    /// <param name="appId">The app's id, such as <c>com.example.notes</c>.</param>
    /// <exception cref="ArgumentException">The id is empty.</exception>
    public LocalStorageSettingsStorage(string appId)
    {
        ArgumentException.ThrowIfNullOrEmpty(appId);
        _prefix = "oneapp:" + appId + ":";
    }

    /// <inheritdoc />
    public string? Read(string name)
    {
        FileSettingsStorage.CheckName(name);
        try
        {
            return Internal.Interop.StorageGet(_prefix + name);
        }
        catch (JSException ex)
        {
            throw new IOException("The browser's storage could not be read: " + ex.Message, ex);
        }
    }

    /// <inheritdoc />
    public void Write(string name, string text)
    {
        FileSettingsStorage.CheckName(name);
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            Internal.Interop.StorageSet(_prefix + name, text);
        }
        catch (JSException ex)
        {
            throw new IOException("The browser's storage could not be written: " + ex.Message, ex);
        }
    }
}
