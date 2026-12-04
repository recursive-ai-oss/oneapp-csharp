using OneApp.Accessibility;
using OnePlatform;
using OnePlatform.Accessibility;

namespace OneApp.Tests;

/// <summary>The kit's activatable controls offer the press action to the platform bridges (AT-SPI Action, UI Automation Invoke, Android clickable), as plain HTML controls do (HTML-AAM).</summary>
public sealed class KitAccessibilityTests : IDisposable
{
    private readonly KitControls _page = new();
    private readonly AppHost _host;
    private readonly PlatformAccessibility _hub;
    private readonly IAccessibilityProvider _provider;

    public KitAccessibilityTests()
    {
        _host = AppHost.Create(new AppOptions(_page)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 500,
            Height = 400,
            Title = "Kit",
            AppId = "org.example.Kit",
            Accessibility = AccessibilityMode.Off,
        });
        _host.Step(0);
        _hub = new PlatformAccessibility(_host, AccessibilityMode.On, "Kit", requireSupport: false);
        _hub.Attach(_host.MainWindow);
        _provider = _hub.ProviderOf(_host.MainWindow)!;
    }

    public void Dispose()
    {
        _hub.Dispose();
        _host.Dispose();
    }

    private IEnumerable<AccessibleNode> All(int id = 0)
    {
        var n = _provider.GetNode(id == 0 ? _provider.RootId : id)!;
        yield return n;
        foreach (var c in n.Children.SelectMany(All))
        {
            yield return c;
        }
    }

    [Theory]
    [InlineData(AccessibleRole.Button, "Save")]
    [InlineData(AccessibleRole.CheckBox, "Agree")]
    [InlineData(AccessibleRole.Switch, "Notify")]
    [InlineData(AccessibleRole.ComboBox, null)]
    [InlineData(AccessibleRole.Button, "Menu")]
    public void ActivatableKitControlsCanBePressed(AccessibleRole role, string? name)
    {
        var node = All().FirstOrDefault(n => n.Role == role && (name is null || n.Name == name));
        Assert.True(node is not null, "no " + role + " " + name + " in: " + string.Join(", ", All().Select(n => n.Role + ":" + n.Name)));
        Assert.True(node!.Actions.HasFlag(AccessibleActions.Press), role + " " + name + " has " + node.Actions);
    }

    [Fact]
    public void MenuItemsAndSelectOptionsCanBePressedWhileTheirPopupIsOpen()
    {
        var page = _page;
        page.Account.Open = true;
        page.Fruit.Open = true;
        _host.Step(0);
        _host.Step(0);
        _hub.MarkDirty();

        var items = All().Where(n => n.Role is AccessibleRole.MenuItem or AccessibleRole.Option).ToList();
        Assert.Contains(items, n => n.Name == "Profile");
        Assert.Contains(items, n => n.Name == "Apple");
        Assert.All(items, n => Assert.True(n.Actions.HasFlag(AccessibleActions.Press), n.Role + " " + n.Name + " " + n.Actions));
    }

    [Fact]
    public void AButtonThatIsEnabledAfterBeingDisabledCanBePressed()
    {
        var page = _page;
        Assert.False(All().First(n => n.Name == "Toggle").Actions.HasFlag(AccessibleActions.Press));

        page.Locked = false;
        _host.Step(0);

        _hub.MarkDirty(); // the host does this after each frame; this hub is not the host's
        Assert.True(All().First(n => n.Name == "Toggle").Actions.HasFlag(AccessibleActions.Press));
    }

    [Fact]
    public void TabsCanBePressedAndADisabledButtonCannot()
    {
        var tabs = All().Where(n => n.Name is "One" or "Two").ToList();
        Assert.Equal(2, tabs.Count);
        Assert.All(tabs, t => Assert.True(t.Actions.HasFlag(AccessibleActions.Press), t.Name + " " + t.Role + " " + t.Actions));
        Assert.False(All().First(n => n.Name == "Off").Actions.HasFlag(AccessibleActions.Press));
    }
}
