using OneApp.Kit;
using OneUI.Components;

namespace Relay;

/// <summary>One destination in the navigation.</summary>
/// <param name="Id">Screen id: overview, deployments, services or settings.</param>
/// <param name="Label">The name shown.</param>
/// <param name="Icon">An icon name from <see cref="Icons"/>.</param>
public sealed record NavItem(string Id, string Label, string Icon);

/// <summary>
/// The whole app: a sidebar on wide windows and a tab bar on narrow ones, four screens, the new-deployment dialog, a command palette and toasts. The same
/// markup serves every window size; media queries choose the layout.
/// </summary>
public partial class RelayApp
{
    /// <summary>The destinations, in order.</summary>
    public static readonly NavItem[] Nav =
    [
        new("overview", "Overview", "overview"),
        new("deployments", "Deployments", "deployments"),
        new("services", "Services", "services"),
        new("settings", "Settings", "settings"),
    ];

    private static readonly Command[] Base =
    [
        new("go-overview", "Go to Overview", "Navigate", "overview"),
        new("go-deployments", "Go to Deployments", "Navigate", "deployments"),
        new("go-services", "Go to Services", "Navigate", "services"),
        new("go-settings", "Go to Settings", "Navigate", "settings"),
        new("new-deployment", "New deployment", "Action", "plus"),
        new("toggle-theme", "Toggle dark mode", "Action", "moon"),
    ];

    /// <summary>The palette's commands.</summary>
    public static readonly Command[] Commands =
    [.. Base, .. SampleData.Services.Select(s => new Command("deploy:" + s, "Deploy " + s + " to staging", "Action", "bolt"))];

    /// <summary>The deployments every screen shares.</summary>
    public DeploymentStore Store { get; } = new();

    /// <summary>The screen to show first: overview, deployments, services or settings.</summary>
    [Param]
    public partial string Screen { get; set; }

    /// <summary>Whether the dark tokens are on.</summary>
    [Param]
    public partial bool Dark { get; set; }

    /// <summary>Accent colour: blue, green, violet or neutral.</summary>
    [Param]
    public partial string Accent { get; set; }

    [State]
    private partial bool DeployOpen { get; set; }

    [State]
    private partial bool PaletteOpen { get; set; }

    private ElementRef Shell { get; } = new();

    /// <summary>Creates the app on the overview screen.</summary>
    public RelayApp()
    {
        Screen = "overview";
        Accent = "blue";
    }

    /// <inheritdoc />
    protected override void OnMounted() => Shell.Focus();

    // A one-item list keyed by the screen: moving to another screen makes a new scrolling box, so it starts at the top.
    private string[] CurrentScreen() => [Screen];

    private string Title() => Nav.First(n => n.Id == Screen).Label;

    private void Go(string id) => Screen = id;

    private void OpenDeploy() => DeployOpen = true;

    private void CloseDeploy()
    {
        DeployOpen = false;
        Shell.Focus();
    }

    private void OpenPalette() => PaletteOpen = true;

    private void ClosePalette()
    {
        PaletteOpen = false;
        Shell.Focus();
    }

    private void Keys(KeyboardEvent e)
    {
        if (e.Key.Equals("k", StringComparison.OrdinalIgnoreCase) && (e.Modifiers & (EventModifiers.Control | EventModifiers.Meta)) != 0)
        {
            e.PreventDefault();
            PaletteOpen = !PaletteOpen;
        }
    }

    private void RunCommand(string id)
    {
        switch (id)
        {
            case "new-deployment":
                DeployOpen = true;
                break;
            case "toggle-theme":
                Dark = !Dark;
                break;
            case var d when d.StartsWith("deploy:", StringComparison.Ordinal):
                QuickDeploy(d["deploy:".Length..]);
                break;
            default:
                Screen = id["go-".Length..];
                break;
        }
    }

    private void QuickDeploy(string service) => Submit(service, "staging", "main", "");

    private void Redeploy(Deployment d) => Submit(d.Service, d.Env, d.Branch, "");

    private void Submit(string service, string env, string branch, string notes)
    {
        var row = Store.Add(service, env, branch, "Maya Chen");
        Toast.Show("Deployment queued", $"{service} to {env} from {branch}");
        SetTimeout(TimeSpan.FromMilliseconds(1200), () => Store.Set(row, DeployStatus.Running, 1));
        SetTimeout(TimeSpan.FromMilliseconds(4500), () =>
        {
            Store.Set(row, DeployStatus.Succeeded, 94);
            Toast.Success("Deployment succeeded", $"{service} is live in {env}.");
        });
    }
}
