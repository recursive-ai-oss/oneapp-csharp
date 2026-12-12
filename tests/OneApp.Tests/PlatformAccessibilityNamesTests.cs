#if ONEAPP_HARNESS
using OneApp.Accessibility;
using OnePlatform;
using OnePlatform.Accessibility;

namespace OneApp.Tests;

/// <summary>What the platform bridges (UI Automation, NSAccessibility) are handed for the common labelled controls: names from each way HTML gives one, heading levels, the select's chosen option as its value.</summary>
[Collection("Harness listeners")]
public sealed class PlatformAccessibilityNamesTests : IDisposable
{
    private const string Page = """
        <body style="margin:0;font:16px/24px sans-serif">
        <h1 id="h1">Notes</h1><h3 id="h3">Body</h3>
        <label for="body">Body text</label> <textarea id="body"></textarea>
        <label for="who">Name</label> <input id="who" type="text" required>
        <input id="aria" type="text" aria-label="Search notes">
        <span id="cap">Caption</span> <input id="by" type="text" aria-labelledby="cap">
        <input id="ph" type="text" placeholder="Email address">
        <input id="hint" type="text" aria-label="Password hint" aria-describedby="help"><p id="help">At least eight characters.</p>
        <label for="plan">Plan</label> <select id="plan"><option>Free</option><option selected>Pro</option></select>
        </body>
        """;

    private readonly HarnessTests _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public void ControlsAreNamedAndHeadingsLeveledAsTheBridgesNeedThem()
    {
        using var host = AppHost.Create(new AppOptions(Page)
        {
            Title = "Names",
            Width = 640,
            Height = 480,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
        });
        host.Step(10);
        var next = 0;
        var snapshot = AtspiSnapshot.Build(host, "names", _ => ++next);
        AccessibleNode Of(string id) => AccessibilityMap.ToNode(snapshot.ById.Values.Single(x => !x.Dom.IsNull && x.Dom.Id == id));

        Assert.Equal((AccessibleRole.Heading, "Notes", 1), (Of("h1").Role, Of("h1").Name, Of("h1").Level));
        Assert.Equal((AccessibleRole.Heading, "Body", 3), (Of("h3").Role, Of("h3").Name, Of("h3").Level));
        Assert.Equal((AccessibleRole.TextArea, "Body text"), (Of("body").Role, Of("body").Name));
        Assert.Equal("Name", Of("who").Name);
        Assert.True(Of("who").States.HasFlag(AccessibleStates.Required));
        Assert.Equal("Search notes", Of("aria").Name);
        Assert.Equal("Caption", Of("by").Name);
        Assert.Equal("Email address", Of("ph").Name);
        Assert.Equal("Email address", Of("ph").Placeholder);
        Assert.Null(Of("who").Placeholder);
        Assert.Equal(("Password hint", "At least eight characters."), (Of("hint").Name, Of("hint").Description));
        Assert.Equal((AccessibleRole.ComboBox, "Plan", "Pro"), (Of("plan").Role, Of("plan").Name, Of("plan").Value));
    }
}
#endif
