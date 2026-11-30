using System.Diagnostics.CodeAnalysis;

namespace OneApp.Harness;

/// <summary>
/// Whether this app was built with the harness. It is a runtime feature switch (<c>OneApp.Harness.Enabled</c>) that the app's build sets from
/// the <c>OneAppHarness</c> MSBuild property: with it false the trimmer and NativeAOT compile the listener and every verb out, and nothing
/// can turn it back on at run time.
/// </summary>
internal static class HarnessSwitch
{
    [FeatureSwitchDefinition("OneApp.Harness.Enabled")]
    internal static bool IsEnabled { get; } = AppContext.TryGetSwitch("OneApp.Harness.Enabled", out var on) && on;
}
