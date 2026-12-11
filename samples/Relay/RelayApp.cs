using OneApp.Kit;
using OneApp.Navigation;
using OneApp.Settings;
using OneUI.Components;

namespace Relay;

/// <summary>One destination in the navigation.</summary>
/// <param name="Id">Screen id: overview, deployments, services or settings.</param>
/// <param name="Label">The name shown.</param>
/// <param name="Icon">An icon name from <see cref="Icons"/>.</param>
public sealed record NavItem(string Id, string Label, string Icon);

/// <summary>
/// The whole app: a sidebar on wide windows and a tab bar on narrow ones, screens that a router moves between (a deployment's page opens on top of the
/// list and Back returns to the list as it was), the new-deployment dialog, a command palette and toasts. The same markup serves every window size; media
/// queries choose the layout. The person's theme, accent and language are kept between runs.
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

    /// <summary>The screens and the addresses they answer to.</summary>
    public static RouteTable Routes() => new RouteTable()
        .Add("overview", "/")
        .Add("deployments", "/deployments")
        .Add("detail", "/deployments/{id}")
        .Add("services", "/services")
        .Add("settings", "/settings");

    /// <summary>The deployments every screen shares.</summary>
    public DeploymentStore Store { get; } = new();

    /// <summary>The person's saved choices.</summary>
    public SettingsStore<RelaySettings> Settings { get; }

    /// <summary>Where the app is: a stack of screens with the current one on top.</summary>
    public Router Router { get; }

    /// <summary>The section to open first: overview, deployments, services or settings. Only read when the app starts; after that the router is the truth.</summary>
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

    [State]
    private partial IReadOnlyList<RouteEntry> Screens { get; set; }

    [State]
    private partial int TopId { get; set; }

    [State]
    private partial string Section { get; set; }

    [State]
    private partial string PageTitle { get; set; }

    [State]
    private partial string Announcement { get; set; }

    [State]
    private partial bool CanGoBack { get; set; }

    [State]
    private partial Strings T { get; set; }

    private ElementRef Shell { get; } = new();

    private ElementRef Heading { get; } = new();

    /// <summary>Creates the app on the overview screen with settings that are not kept anywhere.</summary>
    public RelayApp()
        : this(new SettingsStore<RelaySettings>(new MemorySettingsStorage(), RelayJson.Default.RelaySettings))
    {
    }

    /// <summary>Creates the app with the person's settings and starts it in their language, theme and accent.</summary>
    /// <param name="settings">The saved choices.</param>
    public RelayApp(SettingsStore<RelaySettings> settings)
    {
        Settings = settings;
        Screen = "overview";
        Accent = settings.Value.Accent;
        if (settings.Value.Dark is { } dark)
        {
            Dark = dark;
        }

        T = Strings.SetCulture(settings.Value.Language);
        Router = new Router(Routes());
        Announcement = "";
        Show(Router.Current);
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        Router.Navigated += OnNavigated;
        Strings.Changed += OnLanguage;
        T = Strings.Current;
        // The router may have moved before the page existed (a link in the browser's address bar, a link that launched the app).
        Show(Router.Current);
        if (Screen != "overview" && Router.Current.Name != Screen && Nav.Any(n => n.Id == Screen))
        {
            Router.Reset(SectionUrl(Screen));
        }

        Shell.Focus();
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        Router.Navigated -= OnNavigated;
        Strings.Changed -= OnLanguage;
    }

    private static string SectionUrl(string id) => id == "overview" ? "/" : "/" + id;

    private static string SectionOf(RouteEntry e) => e.Name switch { "detail" => "deployments", "" => "", var n => n };

    private string TitleFor(RouteEntry e) => e.Name switch
    {
        "overview" => T.NavOverview,
        "deployments" => T.NavDeployments,
        "services" => T.NavServices,
        "settings" => T.NavSettings,
        "detail" => T.PageDeployment(e.Param("id")),
        _ => T.PageNotFound,
    };

    // Every move of the router updates what the shell shows, tells a screen reader where it is, and moves focus to the new page's heading, as a
    // page load would. The first page is not announced: the app has just opened.
    private void OnNavigated(NavigationEvent e)
    {
        Show(e.Entry);
        Announcement = T.PageAnnounce(PageTitle);
        Context.AfterCommit(() => Heading.Focus());
    }

    private void Show(RouteEntry entry)
    {
        Screens = Router.Entries;
        TopId = entry.Id;
        Section = SectionOf(entry);
        CanGoBack = Router.CanGoBack;
        PageTitle = TitleFor(entry);
        Router.SetTitle(PageTitle);
    }

    private void OnLanguage(Strings strings)
    {
        T = strings;
        PageTitle = TitleFor(Router.Current);
    }

    // Takes the strings as an argument so a template that calls it re-reads it when the language changes.
    private static string NavLabel(Strings t, string id) => id switch
    {
        "overview" => t.NavOverview,
        "deployments" => t.NavDeployments,
        "services" => t.NavServices,
        _ => t.NavSettings,
    };

    private void Go(string id) => Router.Reset(SectionUrl(id));

    private void GoBack() => Router.Back();

    private void OpenDeployment(string id) => Router.Push(Router.Url("detail", ("id", id)));

    private void SetDark(bool on)
    {
        Dark = on;
        Settings.Update(s => s with { Dark = on });
    }

    private void SetAccent(string accent)
    {
        Accent = accent;
        Settings.Update(s => s with { Accent = accent });
    }

    private void SetLanguage(string language)
    {
        Strings.SetCulture(language);
        Settings.Update(s => s with { Language = language });
    }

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
                SetDark(!Dark);
                break;
            case var d when d.StartsWith("deploy:", StringComparison.Ordinal):
                QuickDeploy(d["deploy:".Length..]);
                break;
            default:
                Go(id["go-".Length..]);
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
