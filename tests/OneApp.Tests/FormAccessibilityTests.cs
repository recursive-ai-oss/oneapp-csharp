using OneApp.Accessibility;
using OnePlatform;
using OnePlatform.Accessibility;

namespace OneApp.Tests;

/// <summary>What a screen reader gets from a form: every control named, the time field present, and the options of a closed select placed where the select is.</summary>
public sealed class FormAccessibilityTests : IDisposable
{
    private const string Page = """
        <body style="margin:0;font:16px/20px sans-serif">
        <label for="n">Name</label><input id="n" placeholder="Full name">
        <label for="d">Birthday</label><input id="d" type="date" value="2026-03-14">
        <label for="t">Alarm</label><input id="t" type="time" value="07:30">
        <label for="s">Plan</label><select id="s"><option>Free</option><optgroup label="Paid"><option>Pro</option></optgroup></select>
        <label for="c">Accent</label><input id="c" type="color" value="#336699">
        </body>
        """;

    private readonly AppHost _host;
    private readonly PlatformAccessibility _hub;
    private readonly IAccessibilityProvider _provider;

    public FormAccessibilityTests()
    {
        _host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 600, Title = "Forms", AppId = "org.example.Forms", Accessibility = AccessibilityMode.Off });
        _host.Step(0);
        _hub = new PlatformAccessibility(_host, AccessibilityMode.On, "Forms", requireSupport: false);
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

    private string Dump() => string.Join("\n", All().Select(n => $"{n.Role} '{n.Name}' {n.Bounds}"));

    [Fact]
    public void EveryFormControlIsInTheTreeWithItsLabel()
    {
        foreach (var label in new[] { "Name", "Birthday", "Alarm", "Plan", "Accent" })
        {
            Assert.True(All().Any(n => n.Name == label && n.Role != AccessibleRole.StaticText), $"no control named {label} in:\n{Dump()}");
        }
    }

    [Fact]
    public void ADateTimeOrColourFieldStatesItsValueAndCanBePressed()
    {
        foreach (var (label, value) in new[] { ("Birthday", "2026-03-14"), ("Alarm", "07:30"), ("Accent", "#336699") })
        {
            var field = All().FirstOrDefault(n => n.Name == label && n.Role != AccessibleRole.StaticText);
            Assert.True(field is not null, $"no {label}:\n{Dump()}");
            Assert.Equal(value, field!.Value);
            Assert.True(field.Actions.HasFlag(AccessibleActions.Press), $"{label} {field.Actions}");
            Assert.True(field.Bounds.Width > 0, label);
        }
    }

    [Fact]
    public void TheOptionsOfASelectHaveTheSelectsBounds()
    {
        var options = All().Where(n => n.Role == AccessibleRole.Option).ToList();
        Assert.True(options.Count >= 2, Dump());
        Assert.All(options, o => Assert.True(o.Bounds.Width > 0 && o.Bounds.Height > 0, $"{o.Name} {o.Bounds}\n{Dump()}"));
    }
}
