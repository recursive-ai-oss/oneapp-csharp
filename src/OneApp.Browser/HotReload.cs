using System.Reflection.Metadata;
using System.Runtime.Versioning;
using OneApp.Browser;

[assembly: MetadataUpdateHandler(typeof(OneApp.Browser.HotReload))]

namespace OneApp.Browser;

/// <summary>
/// Development only: when <c>dotnet watch</c> applies a code change to the running app (a saved template is compiled into code), the components on
/// the page are still the old ones, so each element mounts a new component made from the changed code, in place (loading the page again would start
/// a runtime from the assemblies on disk, which do not have the change). The runtime calls this only in an app
/// that was started for hot reload; the trimmer removes the class from a published app, where metadata updates are off.
/// </summary>
[SupportedOSPlatform("browser")]
internal static class HotReload
{
    /// <summary>Called by the runtime after a change was applied.</summary>
    /// <param name="updatedTypes">The types that changed, or null when it is not known.</param>
    internal static void UpdateApplication(Type[]? updatedTypes)
    {
        if (OperatingSystem.IsBrowser())
        {
            Internal.Interop.ReloadPage();
        }
    }
}
