using IntegrationApp;
using OneApp;

namespace IntegrationApp;

/// <summary>
/// Links, taskbar status, login start and a permission request, and a see-through window.
/// <code>
///   Integration                            open the window; oneappdemo:... links show in it
///   Integration --progress 0.4 --badge 3   start with taskbar progress and a badge
///   Integration --scheme name              use another scheme than oneappdemo
///   Integration --transparent              a frameless see-through panel
///   Integration --register                 register the scheme for this program (a program run in place) and exit
///   Integration --unregister               take that back
///   Integration --autostart on|off|query   change or print login start and exit
/// </code>
/// </summary>
public static class Program
{
    /// <summary>The entry point; on Android the activity calls it on the app's own thread.</summary>
    public static int Main(string[] args)
    {
        string? Option(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        var phone = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        var transparent = args.Contains("--transparent");
        // The installed scheme is in the project; --scheme (or the scheme of a link given at launch) tries another, for a test that must not touch a real one.
        var scheme = Option("--scheme") ?? args.Where(a => !a.StartsWith('-') && a.IndexOf(':') > 0).Select(a => a[..a.IndexOf(':')]).FirstOrDefault() ?? "oneappdemo";
        var page = new IntegrationPage();
        var options = new AppOptions(page)
        {
            Title = "Integration",
            AppId = "dev.oneapp.integration",
            Width = 520,
            Height = 260,
            SingleInstance = !phone,
            UrlSchemes = [scheme],
            Transparent = transparent,
            Frameless = transparent,
        };

        using var host = AppHost.CreateOrActivate(options, args);
        if (host is null)
        {
            return 0;
        }

        if (args.Contains("--register"))
        {
            host.RegisterUrlSchemes();
            return 0;
        }

        if (args.Contains("--unregister"))
        {
            host.UnregisterUrlSchemes();
            return 0;
        }

        if (Option("--autostart") is { } mode)
        {
            // The change is awaited on the host's loop (continuations resume on the UI thread), so it runs inside Run and ends the app when done.
            host.Post(async () =>
            {
                if (mode == "on")
                {
                    await host.EnableAutostartAsync(["--background"]);
                }
                else if (mode == "off")
                {
                    await host.DisableAutostartAsync();
                }

                Console.WriteLine("autostart " + host.GetAutostartState());
                host.Quit();
            });
            host.Run();
            return 0;
        }

        page.Attach(host);
        page.Start(double.TryParse(Option("--progress"), System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : 0, int.TryParse(Option("--badge"), out var b) ? b : 0);
        host.Run();
        return 0;
    }
}
