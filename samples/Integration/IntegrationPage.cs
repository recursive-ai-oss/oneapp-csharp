using OneApp;
using OnePlatform;
using OnePlatform.Shell;
using OneUI.Components;

namespace IntegrationApp;

/// <summary>A page that shows the links that opened the app and drives the taskbar, login start and a permission request.</summary>
public partial class IntegrationPage
{
    private AppHost? _host;
    private double _progress;
    private int _badge;
    private readonly List<string> _links = [];

    [State]
    public partial string LinksText { get; set; }

    [State]
    public partial string StatusText { get; set; }

    [State]
    public partial string PermissionText { get; set; }

    public IntegrationPage()
    {
        LinksText = "No link yet.";
        StatusText = "";
        PermissionText = "";
    }

    /// <summary>Follows the host: links, lifecycle changes and the first status.</summary>
    public void Attach(AppHost host)
    {
        _host = host;
        host.UrlOpened += link =>
        {
            _links.Add(link);
            LinksText = "Links: " + string.Join("  ", _links);
            Log("url " + link);
        };
        host.LifecycleChanged += state =>
        {
            StatusText = "Lifecycle: " + state;
            Log("lifecycle " + state);
        };
        host.Activated += request => Log("activated " + string.Join(' ', request.Arguments));
        Log("started " + string.Join(' ', Environment.GetCommandLineArgs().Skip(1)));
    }

    /// <summary>Applies the starting progress and badge asked for on the command line.</summary>
    public void Start(double progress, int badge)
    {
        if (progress > 0)
        {
            _progress = progress;
            Apply();
        }

        if (badge > 0)
        {
            _badge = badge;
            Apply();
        }
    }

    public void StepProgress()
    {
        _progress = _progress >= 1 ? 0 : Math.Min(1, _progress + 0.2);
        Apply();
    }

    public void AddBadge()
    {
        _badge++;
        Apply();
    }

    public async void ToggleLogin()
    {
        try
        {
            if (_host!.GetAutostartState() == AutostartState.Enabled)
            {
                await _host.DisableAutostartAsync();
            }
            else
            {
                await _host.EnableAutostartAsync(["--background"]);
            }

            StatusText = "Login start: " + _host.GetAutostartState();
        }
        catch (ShellUnavailableException ex)
        {
            StatusText = "Login start unavailable: " + ex.Message;
        }

        Log(StatusText);
    }

    public async void AskCamera()
    {
        var status = await _host!.RequestPermissionAsync(PermissionKind.Camera);
        PermissionText = "Camera: " + status;
        Log(PermissionText);
    }

    private void Apply()
    {
        var w = _host!.MainWindow;
        try
        {
            w.SetTaskbarProgress(_progress > 0 ? TaskbarProgressState.Normal : TaskbarProgressState.None, _progress);
            w.SetBadgeCount(_badge);
            StatusText = $"Progress {_progress:P0}, badge {_badge}";
        }
        catch (ShellUnavailableException ex)
        {
            StatusText = "Taskbar status unavailable: " + ex.Message;
        }

        Log(StatusText);
    }

    // One line per event in the file the ONEAPP_SAMPLE_LOG variable names, so a script can see what the app saw.
    private static void Log(string line)
    {
        if (Environment.GetEnvironmentVariable("ONEAPP_SAMPLE_LOG") is { Length: > 0 } path)
        {
            File.AppendAllText(path, Environment.ProcessId + " " + line + "\n");
        }
    }
}
