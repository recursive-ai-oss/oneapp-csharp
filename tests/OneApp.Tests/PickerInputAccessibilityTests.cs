#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>Date, time and colour fields reach the accessibility tree with their label, their value as the field shows it and a press action.</summary>
[Collection("Harness listeners")]
public sealed class PickerInputAccessibilityTests : IDisposable
{
    private const string Page = """
        <body style="margin:0;font:16px/24px sans-serif">
        <label for="day">Day</label> <input id="day" type="date" value="2026-03-14">
        <label for="at">Start time</label> <input id="at" type="time" value="09:30">
        <label>Stamp <input id="stamp" type="datetime-local" value="2026-03-14T09:30"></label>
        <input id="mon" type="month" value="2026-03" aria-label="Billing month">
        <label for="wk">Week</label> <input id="wk" type="week" value="2026-W11">
        <label for="tint">Tint</label> <input id="tint" type="color" value="#336699">
        <label for="blank">Empty time</label> <input id="blank" type="time">
        <label for="off">Off</label> <input id="off" type="time" value="08:00" disabled>
        </body>
        """;

    private readonly HarnessTests _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public void EveryPickerFieldIsInTheTreeWithItsNameValueAndAction()
    {
        using var host = AppHost.Create(new AppOptions(Page)
        {
            Title = "Pickers",
            Width = 640,
            Height = 360,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
        });
        host.Step(10);
        var next = 0;
        var snapshot = OneApp.Accessibility.AtspiSnapshot.Build(host, "pickers", _ => ++next);
        AccessibleNodeInfo Of(string id)
        {
            var n = snapshot.ById.Values.Single(x => !x.Dom.IsNull && x.Dom.Id == id);
            return new AccessibleNodeInfo(n.Name, n.FieldValue, n.ActionName, n.Box.W > 0 && n.Box.H > 0);
        }

        Assert.Equal(new AccessibleNodeInfo("Day", "2026-03-14", "click", true), Of("day"));
        Assert.Equal(new AccessibleNodeInfo("Start time", "09:30", "click", true), Of("at"));
        Assert.Equal(new AccessibleNodeInfo("Stamp", "2026-03-14T09:30", "click", true), Of("stamp"));
        Assert.Equal(new AccessibleNodeInfo("Billing month", "2026-03", "click", true), Of("mon"));
        Assert.Equal(new AccessibleNodeInfo("Week", "2026-W11", "click", true), Of("wk"));
        Assert.Equal(new AccessibleNodeInfo("Tint", "#336699", "click", true), Of("tint"));
        Assert.Equal(new AccessibleNodeInfo("Empty time", "", "click", true), Of("blank"));
        Assert.Equal(new AccessibleNodeInfo("Off", "08:00", null, true), Of("off"));
    }

    private sealed record AccessibleNodeInfo(string Name, string Value, string? Action, bool HasBox);
}
#endif
