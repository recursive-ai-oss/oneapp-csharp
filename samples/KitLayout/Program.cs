using System.Text.Json.Serialization;
using OneApp;
using OneApp.Settings;
using OneApp.Kit;
using OneApp.Kit.Gallery;
using OnePlatform;

// The kit's sidebar, resizable panels, carousel, charts, input OTP and form layout components.
//
//   KitLayout              open the window
//   KitLayout --dark       the dark theme
//   KitLayout --headless   no window or GPU; drive it through the development listener
//   KitLayout --state DIR  keep the settings file in DIR (default: the user's settings folder)
//
// The sidebar's open state is saved in the app's settings and restored on the next start: the model's OpenChanged event writes it, and the
// constructor of the model reads it.
internal static class Program
{
    internal static int Main(string[] args)
    {
        bool headless = args.Contains("--headless");
        int at = Array.IndexOf(args, "--state");
        string directory = at >= 0 && at + 1 < args.Length ? args[at + 1] : SettingsLocation.DefaultDirectory("dev.oneapp.kitlayout");
        var settings = new SettingsStore<LayoutPreferences>(new FileSettingsStorage(directory), LayoutJson.Default.LayoutPreferences);
        var nav = new SidebarModel(settings.Value.SidebarOpen);
        nav.OpenChanged += open => settings.Update(p => p with { SidebarOpen = open });

        using var host = AppHost.Create(new AppOptions(new GroupCPage { Dark = args.Contains("--dark"), Nav = nav })
        {
            Title = "Kit layout",
            AppId = "dev.oneapp.kitlayout",
            Width = 980,
            Height = 700,
            Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
            UseGpu = !headless,
        });
        host.Run();
        return 0;
    }
}

internal sealed record LayoutPreferences
{
    public bool SidebarOpen { get; set; } = true;
}

[JsonSerializable(typeof(LayoutPreferences))]
internal sealed partial class LayoutJson : JsonSerializerContext
{
}
