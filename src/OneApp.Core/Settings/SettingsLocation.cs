namespace OneApp.Settings;

/// <summary>Where each system keeps a user's settings for an app.</summary>
public static class SettingsLocation
{
    /// <summary>
    /// The folder for an app's settings: <c>$XDG_CONFIG_HOME</c> or <c>~/.config</c> on Linux, <c>%AppData%</c> on Windows, Application Support on
    /// macOS, and the app's own storage on Android and iOS. The app's id becomes the folder name, with anything that is not a plain name part replaced.
    /// </summary>
    /// <param name="appId">The app's id, such as <c>com.example.notes</c>.</param>
    /// <returns>The folder's path (it may not exist yet).</returns>
    /// <exception cref="ArgumentException">The id is empty.</exception>
    public static string DefaultDirectory(string appId)
    {
        ArgumentException.ThrowIfNullOrEmpty(appId);
        // .NET maps ApplicationData to ~/.config on macOS, where per-user app files belong in Application Support.
        var folder = OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsAndroid()
            ? Environment.SpecialFolder.LocalApplicationData
            : Environment.SpecialFolder.ApplicationData;
        var root = Environment.GetFolderPath(folder);
        if (string.IsNullOrEmpty(root))
        {
            root = Path.GetTempPath();
        }

        var name = new string([.. appId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_')]).Trim('.');
        return Path.Combine(root, name.Length == 0 ? "oneapp" : name);
    }
}
