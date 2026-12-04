using OneApp;
using OneApp.Kit;
using OnePlatform;
using Relay;

namespace Relay.Tests;

/// <summary>The Relay sample driven the way a person uses it, on the headless backend: clicks and typing go through the input injector.</summary>
// Both test classes open apps that share the kit's toast model, so they do not run side by side.
[Collection("Relay apps")]
public sealed class RelayTests
{
    private static AppHost Open(int width = 1280, int height = 800, bool dark = false)
    {
        // Messages live on a shared model; start each test without the last one's.
        foreach (var message in ToastModel.Default.Items.ToList())
        {
            ToastModel.Default.Dismiss(message.Id);
        }

        var host = AppHost.Create(new AppOptions(new RelayApp { Dark = dark }) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = width, Height = height });
        host.Step(0);
        return host;
    }

    private static void Click(AppHost host, string id)
    {
        var b = host.BoundsOf(id) ?? throw new InvalidOperationException("no box for #" + id);
        host.Platform.Injector.PointerMove(host.Window.Id, b.X + b.W / 2, b.Y + b.H / 2);
        host.Step(0);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, true);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
    }

    private static void Type(AppHost host, string id, string text)
    {
        Click(host, id);
        host.Platform.Injector.Text(host.Window.Id, text);
        host.Step(0);
    }

    private static void Press(AppHost host, Key key)
    {
        host.Platform.Injector.KeyPress(host.Window.Id, key);
        host.Step(0);
    }

    private static int Count(AppHost host, string selector) => host.Page!.Page.Document.Root.QuerySelectorAll(selector).Count;

    private static bool Exists(AppHost host, string id) => host.BoundsOf(id) is { W: > 0 };

    [Fact]
    public void StartsOnTheOverviewAndNavigationChangesTheScreen()
    {
        using var host = Open();
        Assert.Equal("Overview", host.TextOf("page-title"));
        Assert.True(Exists(host, "kpis"));
        Click(host, "nav-deployments");
        Assert.Equal("Deployments", host.TextOf("page-title"));
        Assert.True(Exists(host, "deployments-table"));
        Click(host, "nav-services");
        Assert.Equal(8, Count(host, "#service-grid .service"));
        Click(host, "nav-settings");
        Assert.True(Exists(host, "profile-name"));
    }

    [Fact]
    public void SearchNarrowsTheTableAndAnEmptyResultOffersToClearIt()
    {
        using var host = Open();
        Click(host, "nav-deployments");
        Assert.Equal("Showing 1-8 of 28", host.TextOf("count"));
        Type(host, "search", "billing");
        Assert.Matches(@"of \d+$", host.TextOf("count")!);
        Assert.NotEqual("Showing 1-8 of 28", host.TextOf("count"));
        Type(host, "search", "zzz");
        Assert.True(Exists(host, "empty"));
        Assert.Equal("0 deployments", host.TextOf("count"));
        Click(host, "clear-filters");
        Assert.Equal("Showing 1-8 of 28", host.TextOf("count"));
    }

    [Fact]
    public void SortingAColumnReordersTheRowsAndTheSecondPressReversesThem()
    {
        using var host = Open();
        Click(host, "nav-deployments");
        string Firsts() => string.Join(",", host.Page!.Page.Document.Root.QuerySelectorAll("#deployments-table tbody tr td:first-child").Select(n => host.Page!.GetTextContent(n)));
        string byAge = Firsts();
        Click(host, "sort-duration");
        string up = Firsts();
        Click(host, "sort-duration");
        string down = Firsts();
        Assert.NotEqual(byAge, up);
        Assert.NotEqual(up, down);
    }

    [Fact]
    public void ThePagerWalksThroughEveryDeployment()
    {
        using var host = Open();
        Click(host, "nav-deployments");
        Click(host, "page-next");
        Click(host, "page-next");
        Click(host, "page-next");
        Assert.Equal("Showing 25-28 of 28", host.TextOf("count"));
    }

    [Fact]
    public void TheDeploymentFormRefusesAnEmptyForm()
    {
        using var host = Open();
        Click(host, "nav-deployments");
        Click(host, "new-deployment");
        Assert.True(Exists(host, "deploy-form"));
        Click(host, "deploy-submit");
        Assert.True(Exists(host, "service-error"));
        Assert.True(Exists(host, "branch-error"));
        Assert.True(Exists(host, "deploy-form"));
    }

    [Fact]
    public void AValidDeploymentClosesTheFormAddsARowAndShowsAToast()
    {
        using var host = Open();
        Click(host, "nav-deployments");
        Click(host, "new-deployment");
        ChooseService(host, "checkout");
        Type(host, "deploy-branch", "release/3.0");
        Click(host, "deploy-submit");
        Assert.False(Exists(host, "deploy-form"));
        Assert.Equal("Showing 1-8 of 29", host.TextOf("count"));
        Assert.Contains("Deployment queued", host.Page!.GetTextContent(host.Page.Page.Document.Root.QuerySelector("[data-slot=toast-viewport]")!));
        Assert.Equal("d-4822", host.Page.GetTextContent(host.Page.Page.Document.Root.QuerySelector("#deployments-table tbody tr td:first-child")!));
    }

    [Fact]
    public void AProductionDeploymentNeedsAConfirmation()
    {
        using var host = Open();
        Click(host, "new-deployment");
        ChooseService(host, "billing");
        Click(host, "deploy-env");
        Click(host, OptionId(host, "deploy-env-list", "production"));
        Type(host, "deploy-branch", "main");
        Click(host, "deploy-submit");
        Assert.True(Exists(host, "confirm-error"));
        Click(host, "deploy-confirm");
        Click(host, "deploy-submit");
        Assert.False(Exists(host, "deploy-form"));
    }

    [Fact]
    public void ABranchWithSpacesIsRefused()
    {
        using var host = Open();
        Click(host, "new-deployment");
        ChooseService(host, "auth");
        Type(host, "deploy-branch", "my branch");
        Click(host, "deploy-submit");
        Assert.True(Exists(host, "branch-error"));
        Assert.True(Exists(host, "deploy-form"));
    }

    [Fact]
    public void TheCommandPaletteOpensFromTheKeyboardFiltersAndRuns()
    {
        using var host = Open();
        host.Platform.Injector.Key(host.Window.Id, Key.LeftControl, true);
        Press(host, Key.K);
        host.Platform.Injector.Key(host.Window.Id, Key.LeftControl, false);
        Assert.True(Exists(host, "palette-input"));
        host.Platform.Injector.Text(host.Window.Id, "serv");
        host.Step(0);
        Assert.Equal(1, Count(host, "#palette-list li"));
        Press(host, Key.Enter);
        Assert.False(Exists(host, "palette-input"));
        Assert.Equal("Services", host.TextOf("page-title"));
    }

    [Fact]
    public void ArrowingPastTheVisibleRowsScrollsThePaletteListAndKeepsTheHighlightInView()
    {
        using var host = Open();
        host.Platform.Injector.Key(host.Window.Id, Key.LeftControl, true);
        Press(host, Key.K);
        host.Platform.Injector.Key(host.Window.Id, Key.LeftControl, false);
        var list = host.BoundsOf("palette-list")!.Value;
        Assert.True(Count(host, "#palette-list li") > 10);
        for (int i = 0; i < 12; i++)
        {
            Press(host, Key.ArrowDown);
            var row = host.BoundsOf("cmd-" + RelayApp.Commands[i + 1].Id)!.Value;
            Assert.True(row.Y >= list.Y - 0.5 && row.Y + row.H <= list.Y + list.H + 0.5, $"row {i + 1} at {row.Y}+{row.H} is outside the list {list.Y}+{list.H}");
        }

        // Wrapping from the last row back to the first scrolls up again.
        for (int i = 0; i < RelayApp.Commands.Length - 12; i++)
        {
            Press(host, Key.ArrowDown);
        }

        var first = host.BoundsOf("cmd-" + RelayApp.Commands[0].Id)!.Value;
        Assert.True(first.Y >= list.Y - 0.5 && first.Y + first.H <= list.Y + list.H + 0.5);
    }

    [Fact]
    public void TheThemeButtonSwitchesTheTokenSet()
    {
        using var host = Open();
        Assert.Equal(0, Count(host, ".theme.dark"));
        Click(host, "toggle-theme");
        Assert.Equal(1, Count(host, ".theme.dark"));
        Click(host, "toggle-theme");
        Assert.Equal(0, Count(host, ".theme.dark"));
    }

    [Fact]
    public void AResizeSwapsTheSidebarForTheTabBar()
    {
        using var host = Open(1280, 800);
        Assert.True(Exists(host, "sidebar"));
        Assert.False(Exists(host, "tabbar"));
        host.Window.RequestSize(390, 800);
        for (int i = 0; i < 4; i++)
        {
            host.Step(20);
        }

        Assert.False(Exists(host, "sidebar"));
        Assert.True(Exists(host, "tabbar"));
    }

    [Fact]
    public void APhoneSizedWindowIsUsableWithTouchSizedTargets()
    {
        using var host = Open(390, 800);
        Assert.False(Exists(host, "sidebar"));
        Click(host, "tab-services");
        Assert.Equal("Services", host.TextOf("page-title"));
        Click(host, "tab-deployments");
        Assert.True(Exists(host, "deployments-cards"));
        Assert.False(Exists(host, "deployments-table"));
        foreach (string id in new[] { "tab-overview", "tab-settings", "toggle-theme", "new-deployment-compact", "open-palette" })
        {
            var box = host.BoundsOf(id)!.Value;
            Assert.True(box.H >= 44 && box.W >= 44, $"#{id} is {box.W}x{box.H}");
        }
    }

    [Fact]
    public void EveryButtonAndFieldHasAnAccessibleName()
    {
        using var host = Open();
        foreach (string screen in new[] { "overview", "deployments", "services", "settings" })
        {
            Click(host, "nav-" + screen);
            var page = host.Page!;
            foreach (var el in page.Page.Document.Root.QuerySelectorAll("button, input, textarea, [role=switch], [role=checkbox], [role=combobox]"))
            {
                bool named = !string.IsNullOrWhiteSpace(page.GetTextContent(el)) || !string.IsNullOrWhiteSpace(page.GetAttribute(el, "aria-label"))
                    || !string.IsNullOrWhiteSpace(page.GetAttribute(el, "placeholder")) || !string.IsNullOrWhiteSpace(page.GetAttribute(el, "id"));
                Assert.True(named, $"an unnamed control on {screen}");
            }
        }
    }

    [Fact]
    public void TheSinceFilterIsADatePickerDrivenByTheKeyboard()
    {
        using var host = Open();
        Click(host, "nav-deployments");
        Assert.Equal("Showing 1-8 of 28", host.TextOf("count"));
        Assert.Equal("Started since", host.TextOf("filter-since")!.Trim());

        // Open it: focus lands on today's cell, the sample clock's 3 December.
        Click(host, "since-filter");
        var page = host.Page!;
        Assert.Equal(1, Count(host, "[role=dialog] [role=grid]"));
        Assert.Contains("December 3", ActiveLabel(host));

        // Back one day and pick it with Enter: the panel closes, the label and the table follow.
        Press(host, Key.ArrowLeft);
        Assert.Contains("December 2", ActiveLabel(host));
        Press(host, Key.Enter);
        Assert.Equal(0, Count(host, "[role=dialog]"));
        Assert.Equal("Dec 2, 2026", host.TextOf("filter-since")!.Trim());
        int expected = SampleData.CreateDeployments().Count(d => DateOnly.FromDateTime(d.Started) >= new DateOnly(2026, 12, 2));
        Assert.InRange(expected, 1, 27);
        Assert.Equal($"Showing 1-{Math.Min(8, expected)} of {expected}", host.TextOf("count"));

        // Reopen on the chosen day, a month back, then Escape closes without changing the value.
        Click(host, "since-filter");
        Assert.Contains("December 2", ActiveLabel(host));
        Press(host, Key.PageUp);
        Assert.Contains("November 2", ActiveLabel(host));
        Press(host, Key.Escape);
        Assert.Equal(0, Count(host, "[role=dialog]"));
        Assert.Equal("Dec 2, 2026", host.TextOf("filter-since")!.Trim());
        Assert.Equal($"Showing 1-{Math.Min(8, expected)} of {expected}", host.TextOf("count"));

        // The days after the sample's today cannot be picked.
        Click(host, "since-filter");
        Assert.Equal("true", page.GetAttribute(page.Page.Document.Root.QuerySelectorAll("[role=dialog] [data-day='2026-12-04']")[0], "aria-disabled"));
        Press(host, Key.Escape);
    }

    private static string ActiveLabel(AppHost host)
    {
        var page = host.Page!;
        var active = page.FocusedElement;
        return active.IsNull ? "none" : page.GetAttribute(active, "aria-label") ?? "none";
    }

    [Fact]
    public void ProfileSettingsValidateTheEmailBeforeSaving()
    {
        using var host = Open();
        Click(host, "nav-settings");
        Click(host, "profile-email");
        for (int i = 0; i < 20; i++)
        {
            Press(host, Key.Backspace);
        }

        host.Platform.Injector.Text(host.Window.Id, "nobody");
        host.Step(0);
        Click(host, "save-profile");
        Assert.True(Exists(host, "email-error"));
        Click(host, "profile-email");
        for (int i = 0; i < 20; i++)
        {
            Press(host, Key.Backspace);
        }

        host.Platform.Injector.Text(host.Window.Id, "ada@example.com");
        host.Step(0);
        Assert.False(Exists(host, "email-error"));
    }

    private static void ChooseService(AppHost host, string name)
    {
        Click(host, "deploy-service");
        Click(host, OptionId(host, "deploy-service-list", name));
    }

    [Fact]
    public void TappingTheBranchLabelFocusesTheBranchField()
    {
        using var host = Open(1024, 768);
        Click(host, "new-deployment");
        var page = host.Page!;
        var label = page.Page.Document.Root.QuerySelector("label[for=deploy-branch]");
        Assert.False(label.IsNull);
        var r = page.Layout.GetBoundingClientRect(label);
        var scale = host.Window.Scale;
        host.Platform.Injector.Tap(host.Window.Id, (float)((r.X + 5) * scale), (float)((r.Y + (r.Height / 2)) * scale));
        host.Step(0);
        Assert.Equal("deploy-branch", page.GetAttribute(page.FocusedElement, "id"));
    }

    // A tablet's keyboard leaves less room than the dialog needs. The dialog scrolls inside what is left, so the buttons stay reachable by
    // a finger and by the harness's tap, which scrolls the target into view first.
    [Fact]
    public void ADialogTallerThanTheSpaceAboveTheKeyboardScrollsAndItsCancelButtonStillTaps()
    {
        using var host = Open(1024, 768);
        Click(host, "new-deployment");
        Assert.Equal(1, Count(host, "[role=dialog]"));
        Type(host, "deploy-branch", "release-7");
        host.Platform.Injector.KeyboardChanged(host.Window.Id, 400);
        host.Step(0);
        var cancel = host.BoundsOf("deploy-cancel")!.Value;
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        var scale = host.Window.Scale;

        // Scroll the dialog by a finger drag until the button is above the keyboard, as a person would.
        for (var i = 0; i < 6 && host.BoundsOf("deploy-cancel")!.Value.Y + host.BoundsOf("deploy-cancel")!.Value.H > 368; i++)
        {
            inj.TouchDown(id, 1, 500 * scale, 300 * scale);
            host.Step(0);
            for (var m = 1; m <= 6; m++)
            {
                Thread.Sleep(16);
                inj.TouchMove(id, 1, 500 * scale, (300 - (m * 20)) * scale);
                host.Step(0);
            }

            inj.TouchUp(id, 1, 500 * scale, 180 * scale);
            host.Step(0);
            Thread.Sleep(300);
            host.Step(0);
        }

        cancel = host.BoundsOf("deploy-cancel")!.Value;
        Assert.True(cancel.Y + cancel.H <= 368 && cancel.Y >= 0, $"Cancel at y {cancel.Y}..{cancel.Y + cancel.H}");
        inj.TouchDown(id, 1, (cancel.X + cancel.W / 2) * scale, (cancel.Y + cancel.H / 2) * scale);
        host.Step(0);
        inj.TouchUp(id, 1, (cancel.X + cancel.W / 2) * scale, (cancel.Y + cancel.H / 2) * scale);
        host.Step(0);
        Assert.Equal(0, Count(host, "[role=dialog]"));
    }

    // The kit gives options generated ids; find the one inside the named list that stands for this value.
    private static string OptionId(AppHost host, string listId, string value)
    {
        var page = host.Page!;
        var list = page.Page.Document.Root.QuerySelector("#" + listId)!;
        foreach (var option in list.QuerySelectorAll("[role=option]"))
        {
            if (page.GetAttribute(option, "data-value") == value)
            {
                return page.GetAttribute(option, "id")!;
            }
        }

        throw new InvalidOperationException($"no option {value} in #{listId}");
    }
}
