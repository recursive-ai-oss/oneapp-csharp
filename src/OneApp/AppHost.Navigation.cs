using System.Text.Json.Serialization.Metadata;
using OneApp.Navigation;
using OneApp.Settings;

namespace OneApp;

// The app's router and settings, tied to the system: the back gesture, the mouse's back button, Alt+Left, links that open the app, and the per-user folder.
public sealed partial class AppHost
{
    private Router? _router;

    /// <summary>
    /// The app's router, when it has one (<see cref="AppOptions.Router"/>, or set here). The host connects it to the system's ways back: the phone's
    /// back gesture or button (after an open dialog or menu has taken it), the mouse's back and forward buttons, Alt+Left and Alt+Right (Command+[
    /// and Command+] on macOS), and links that open the app (<see cref="UrlOpened"/>), which go to <see cref="Router.Open"/>. A page that handles the
    /// key itself and cancels it keeps it. Set on the UI thread.
    /// </summary>
    public Router? Router
    {
        get => _router ?? _options.Router;
        set => _router = value;
    }

    /// <summary>The folder <see cref="OpenSettings{T}"/> keeps its files in: <see cref="AppOptions.StateDirectory"/> when set, otherwise the system's per-user configuration folder for <see cref="AppOptions.AppId"/> (see <see cref="SettingsLocation.DefaultDirectory"/>).</summary>
    public string SettingsDirectory => _options.StateDirectory ?? SettingsLocation.DefaultDirectory(_options.AppId);

    /// <summary>
    /// Opens the app's per-user settings in <see cref="SettingsDirectory"/>. Writes are safe against a crash: the old file stays whole until the new
    /// one has replaced it.
    /// </summary>
    /// <typeparam name="T">The settings class; see <see cref="SettingsStore{T}"/>.</typeparam>
    /// <param name="info">The serialisation metadata from the app's <c>JsonSerializerContext</c>.</param>
    /// <param name="name">The document's name, one store per name.</param>
    /// <returns>The store, holding what was saved or the defaults.</returns>
    /// <exception cref="ArgumentException">The name is not a plain word (letters, digits, <c>.</c>, <c>-</c>, <c>_</c>).</exception>
    public SettingsStore<T> OpenSettings<T>(JsonTypeInfo<T> info, string name = "settings")
        where T : class, new() =>
        new(new FileSettingsStorage(SettingsDirectory), info, name);
}
