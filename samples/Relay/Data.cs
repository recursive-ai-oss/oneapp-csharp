using System.Globalization;

namespace Relay;

/// <summary>Where a deployment is in its life.</summary>
public enum DeployStatus
{
    /// <summary>Waiting for a runner.</summary>
    Queued,

    /// <summary>Building or rolling out.</summary>
    Running,

    /// <summary>Live.</summary>
    Succeeded,

    /// <summary>Stopped with an error.</summary>
    Failed,
}

/// <summary>One row of the deployments table.</summary>
public sealed class Deployment
{
    /// <summary>The short identifier shown in the first column.</summary>
    public required string Id { get; init; }

    /// <summary>The service that was deployed.</summary>
    public required string Service { get; init; }

    /// <summary>The target environment: production, staging or preview.</summary>
    public required string Env { get; init; }

    /// <summary>The branch it was built from.</summary>
    public required string Branch { get; init; }

    /// <summary>Who started it.</summary>
    public required string Author { get; init; }

    /// <summary>Minutes since it started; a made-up clock so the sample looks the same every run.</summary>
    public int AgeMinutes { get; set; }

    /// <summary>How long it ran, in seconds.</summary>
    public int DurationSeconds { get; set; }

    /// <summary>The state it is in.</summary>
    public DeployStatus Status { get; set; }

    /// <summary>The state as a word, for filters and screen readers.</summary>
    public string StatusText => Status.ToString();

    /// <summary>When it started, on the sample's made-up clock.</summary>
    public DateTime Started => SampleData.Now.AddMinutes(-AgeMinutes);

    /// <summary>"3 min ago", "2 h ago", "4 d ago".</summary>
    public string When => AgeMinutes < 1 ? "just now" : AgeMinutes < 60 ? AgeMinutes + " min ago" : AgeMinutes < 1440 ? AgeMinutes / 60 + " h ago" : AgeMinutes / 1440 + " d ago";

    /// <summary>"2m 05s", or a dash while it has not finished.</summary>
    public string Duration => Status is DeployStatus.Queued ? "-" : DurationSeconds < 60 ? DurationSeconds + "s" : (DurationSeconds / 60).ToString(CultureInfo.InvariantCulture) + "m " + (DurationSeconds % 60).ToString("00", CultureInfo.InvariantCulture) + "s";
}

/// <summary>A service the team runs.</summary>
public sealed class ServiceInfo
{
    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>What it does.</summary>
    public required string Description { get; init; }

    /// <summary>Share of requests answered over the last 30 days, in percent.</summary>
    public required double Uptime { get; init; }

    /// <summary>Median response time in milliseconds.</summary>
    public required int LatencyMs { get; init; }

    /// <summary>Whether the service is degraded right now.</summary>
    public bool Degraded { get; init; }

    /// <summary>The last week of requests per hour, for the card's sparkline.</summary>
    public required double[] Trend { get; init; }
}

/// <summary>The sample's made-up numbers. Everything is computed from fixed seeds, so every run (and the browser build) shows the same data.</summary>
public static class SampleData
{
    /// <summary>The sample's clock: "now" for ages, dates and the calendar's today, fixed so every run looks the same.</summary>
    public static readonly DateTime Now = new(2026, 12, 3, 14, 30, 0, DateTimeKind.Unspecified);

    /// <summary>The services, environments and people used by the sample.</summary>
    public static readonly string[] Services = ["api-gateway", "billing", "checkout", "search", "notifications", "web-app", "auth", "analytics"];

    /// <summary>The environments a deployment can target.</summary>
    public static readonly string[] Environments = ["production", "staging", "preview"];

    private static readonly string[] People = ["Maya Chen", "Tomás Rivera", "Ife Okafor", "Lena Fischer", "Sam Patel", "Noor Haddad"];

    private static readonly string[] Branches = ["main", "release/2.14", "fix/cart-rounding", "feat/saved-searches", "chore/deps", "feat/invoice-pdf", "fix/session-expiry", "perf/query-cache"];

    /// <summary>The initial deployments, newest first.</summary>
    public static List<Deployment> CreateDeployments()
    {
        var list = new List<Deployment>();
        uint seed = 7;
        int age = 4;
        for (int i = 0; i < 28; i++)
        {
            seed = seed * 1664525u + 1013904223u;
            uint r = seed >> 8;
            var status = r % 11 == 0 ? DeployStatus.Failed : DeployStatus.Succeeded;
            list.Add(new Deployment
            {
                Id = "d-" + (4821 - i).ToString(CultureInfo.InvariantCulture),
                Service = Services[(int)(r % Services.Length)],
                Env = (r >> 3) % 7 < 4 ? "production" : (r >> 3) % 7 < 6 ? "staging" : "preview",
                Branch = Branches[(int)((r >> 5) % Branches.Length)],
                Author = People[(int)((r >> 7) % People.Length)],
                AgeMinutes = age,
                DurationSeconds = 48 + (int)((r >> 9) % 260),
                Status = status,
            });
            age += 17 + (int)((r >> 4) % 190);
        }

        list[0].Status = DeployStatus.Running;
        list[0].DurationSeconds = 71;
        return list;
    }

    /// <summary>The services with their health numbers.</summary>
    public static List<ServiceInfo> CreateServices()
    {
        string[] about =
        [
            "Routes every public request", "Invoices, plans and payments", "Cart, tax and order placement", "Full-text search over the catalogue",
            "Email, push and in-app messages", "The customer-facing site", "Sign-in, sessions and tokens", "Event pipeline and reports",
        ];
        double[] uptime = [99.99, 99.97, 99.92, 99.95, 99.71, 99.98, 99.99, 99.84];
        int[] latency = [42, 118, 96, 64, 210, 38, 55, 340];
        var list = new List<ServiceInfo>();
        for (int i = 0; i < Services.Length; i++)
        {
            list.Add(new ServiceInfo
            {
                Name = Services[i],
                Description = about[i],
                Uptime = uptime[i],
                LatencyMs = latency[i],
                Degraded = i == 4,
                Trend = Series(24, 40 + i * 9, 18, 100 + i),
            });
        }

        return list;
    }

    /// <summary>A smooth, repeatable series: a slow wave, a faster wave and a little noise.</summary>
    /// <param name="count">How many points.</param>
    /// <param name="baseline">The middle value.</param>
    /// <param name="swing">How far it moves either side.</param>
    /// <param name="seed">Different seeds give different shapes.</param>
    public static double[] Series(int count, double baseline, double swing, int seed)
    {
        var values = new double[count];
        uint s = (uint)seed * 2654435761u;
        for (int i = 0; i < count; i++)
        {
            s = s * 1664525u + 1013904223u;
            double noise = ((s >> 10) % 1000) / 1000.0 - 0.5;
            values[i] = Math.Round(baseline + swing * (0.6 * Math.Sin((i + seed) * 0.45) + 0.3 * Math.Sin((i + seed) * 1.3)) + swing * 0.35 * noise, 1);
        }

        return values;
    }
}
