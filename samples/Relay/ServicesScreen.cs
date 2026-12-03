using System.Globalization;
using OneApp.Kit;
using OneUI.Components;

namespace Relay;

/// <summary>One card per service: health numbers, a trend line, an auto-deploy switch and a deploy button.</summary>
public partial class ServicesScreen
{
    /// <summary>Called with the service to deploy.</summary>
    [Param]
    public partial Action<string>? OnDeploy { get; set; }

    /// <summary>The services shown.</summary>
    public List<ServiceInfo> Services { get; } = SampleData.CreateServices();

    [State]
    private partial HashSet<string> Auto { get; set; }

    /// <summary>Creates the screen with auto-deploy on for two services.</summary>
    public ServicesScreen()
    {
        Auto = ["web-app", "api-gateway"];
    }

    private bool IsAuto(string name) => Auto.Contains(name);

    private void SetAuto(string name, bool on)
    {
        if (on)
        {
            Auto.Add(name);
        }
        else
        {
            Auto.Remove(name);
        }

        NotifyAutoChanged();
        Toast.Show(on ? "Auto-deploy on" : "Auto-deploy off", on ? $"{name} deploys when main changes." : $"{name} waits for you to deploy it.");
    }

    private static string Uptime(ServiceInfo s) => s.Uptime.ToString("0.00", CultureInfo.InvariantCulture) + "%";
}
