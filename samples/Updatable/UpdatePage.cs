using OneApp;
using OneApp.Kit;
using OneApp.Update;
using OneUI.Components;

namespace Updatable;

/// <summary>The window: the running version, a check button and the kit's update banner driven by the app's <see cref="AppUpdater"/>.</summary>
public partial class UpdatePage
{
    private AppHost? _host;
    private AppUpdater? _updater;

    [State]
    public partial string Version { get; set; }

    [State]
    public partial string Status { get; set; }

    [State]
    public partial UpdateBannerState Banner { get; set; }

    [State]
    public partial string? OfferedVersion { get; set; }

    [State]
    public partial double Progress { get; set; }

    [State]
    public partial string? Message { get; set; }

    public UpdatePage()
    {
        Version = "";
        Status = "";
    }

    /// <summary>Connects the page to the host's updater; changes arrive on a pool thread, so they are posted to the UI thread.</summary>
    public void Attach(AppHost host)
    {
        _host = host;
        _updater = host.Updater;
        Version = _updater?.CurrentVersion ?? "unknown";
        RecordStart();
        Status = _updater is null ? "This build has no update address." : "Not checked yet.";
        if (_updater is not null)
        {
            _updater.StateChanged += () => host.Post(Refresh);
            // Check once at start and then every six hours; UPDATABLE_AUTOCHECK=0 leaves it to the button, for runs that press it.
            if (Environment.GetEnvironmentVariable("UPDATABLE_AUTOCHECK") != "0")
            {
                _updater.ScheduleChecks(TimeSpan.FromHours(6));
            }
        }
    }

    // One line per start in the temp folder, so a run can see which version a restarted app reports without a window or a listener.
    private void RecordStart()
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "updatable-started.log"), $"{Environment.ProcessId} {Version}{Environment.NewLine}");
            // The app's own data, in the user's data folder: an update must leave it as it was.
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "org.recursiveai.Updatable");
            Directory.CreateDirectory(data);
            File.AppendAllText(Path.Combine(data, "starts.log"), $"{Version}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Only a convenience for test runs.
        }
    }

    private void Refresh()
    {
        if (_updater is not { } u)
        {
            return;
        }

        Progress = u.Progress;
        OfferedVersion = u.Available?.Version;
        Message = u.LastError?.Message;
        (Banner, Status) = u.State switch
        {
            UpdateState.Available => (UpdateBannerState.Available, $"Version {u.Available?.Version} is available."),
            UpdateState.Downloading => (UpdateBannerState.Downloading, "Downloading."),
            UpdateState.Ready => (UpdateBannerState.Ready, "Ready to install."),
            UpdateState.Applying => (UpdateBannerState.Hidden, "Installing."),
            UpdateState.Failed => (UpdateBannerState.Failed, "The last step failed."),
            UpdateState.UpToDate => (UpdateBannerState.Hidden, "This is the newest version."),
            _ => (UpdateBannerState.Hidden, Status),
        };
    }

    private void Check() => _ = Run(() => _updater!.CheckAsync());

    private void Dismiss() => Banner = UpdateBannerState.Hidden;

    // The banner's one button takes the next step: download, then install and restart.
    private void Act()
    {
        if (_updater is not { } u)
        {
            return;
        }

        _ = u.State switch
        {
            UpdateState.Available or UpdateState.Failed when u.Available is not null && u.LastError?.Error is not (UpdateError.Network or UpdateError.BadSignature) => Run(() => u.DownloadAsync()),
            UpdateState.Ready => Run(() => u.ApplyAsync()),
            _ => Run(() => u.CheckAsync()),
        };
    }

    private static async Task Run(Func<Task> step)
    {
        try
        {
            await step().ConfigureAwait(false);
        }
        catch (UpdateException)
        {
            // The updater keeps the error and the page shows it.
        }
    }
}
