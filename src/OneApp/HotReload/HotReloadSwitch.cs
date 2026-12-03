using System.Diagnostics.CodeAnalysis;

namespace OneApp.HotReload;

/// <summary>
/// Whether this app was built with hot reload. It is a runtime feature switch (<c>OneApp.HotReload.Enabled</c>) that the app's build sets from
/// the <c>OneAppHotReload</c> MSBuild property: with it false the trimmer and NativeAOT compile the file watcher, the build runner and the
/// restart path out, and nothing at run time can turn them back on.
/// </summary>
internal static class HotReloadSwitch
{
    [FeatureSwitchDefinition("OneApp.HotReload.Enabled")]
    internal static bool IsEnabled { get; } = AppContext.TryGetSwitch("OneApp.HotReload.Enabled", out var on) && on;
}
