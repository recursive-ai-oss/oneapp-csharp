using OneApp.Update;

namespace OneApp;

public sealed partial class AppHost
{
    private AppUpdater? _updater;

    /// <summary>
    /// The app's in-app updater, or null when the build has no update address (<c>OneAppUpdateUrl</c>) and <see cref="AppOptions.Updates"/> is not set.
    /// Created on first use; quitting the host is how it ends the app before a restart. See <c>docs/updates.md</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The version in the build is not dotted numbers.</exception>
    public AppUpdater? Updater
    {
        get
        {
            if (_updater is not null)
            {
                return _updater;
            }

            if (_options.Updates is null && AppContext.GetData("OneApp.Update.Url") is not string)
            {
                return null;
            }

            var o = _options.Updates ?? new AppUpdaterOptions();
            o.Exit ??= () =>
            {
                Quit();
                Wake();
            };
            o.AppId ??= AppContext.GetData("OneApp.Update.AppId") as string ?? _options.AppId;
            return _updater = new AppUpdater(o);
        }
    }
}
