using System.Globalization;
using OneApp.Kit;
using OneUI.Components;

namespace Relay;

/// <summary>The landing screen: headline numbers, traffic and weekly charts, and the latest activity.</summary>
public partial class OverviewScreen
{
    private static readonly string[] DayNames = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

    /// <summary>The deployments to summarise. Required.</summary>
    [Param(Required = true)]
    public partial DeploymentStore Store { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>The range tabs of the traffic chart.</summary>
    public TabsModel Range { get; } = new("7d");

    private readonly double[] _week = SampleData.Series(7, 4800, 2200, 3);
    private readonly double[] _month = SampleData.Series(30, 5200, 1900, 5);
    private readonly double[] _weekly = [34, 41, 38, 52, 47, 58, 44, 61, 55, 49, 67, 63];
    private readonly double[] _weeklyFailed = [3, 2, 4, 3, 5, 2, 4, 3, 2, 5, 3, 4];

    /// <summary>The seven daily values of the traffic chart.</summary>
    public double[] Week => _week;

    /// <summary>The thirty daily values of the traffic chart.</summary>
    public double[] Month => _month;

    /// <summary>Labels for <see cref="Week"/>.</summary>
    public string[] WeekLabels { get; } = DayNames;

    /// <summary>Labels for <see cref="Month"/>: dates counting back from the sample's fixed "today".</summary>
    public string[] MonthLabels { get; } = Enumerable.Range(0, 30).Select(i => new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc).AddDays(i - 29).ToString("MMM d", CultureInfo.InvariantCulture)).ToArray();

    /// <summary>Deployments per week.</summary>
    public double[] Weekly => _weekly;

    /// <summary>Failed deployments per week.</summary>
    public double[] WeeklyFailed => _weeklyFailed;

    /// <summary>Labels for <see cref="Weekly"/>.</summary>
    public string[] WeeklyLabels { get; } = Enumerable.Range(0, 12).Select(i => new DateTime(2026, 9, 14, 0, 0, 0, DateTimeKind.Utc).AddDays(7 * i).ToString("MMM d", CultureInfo.InvariantCulture)).ToArray();

    /// <summary>Sparkline data for the four cards.</summary>
    public double[] TrendA { get; } = SampleData.Series(24, 30, 12, 11);

    /// <inheritdoc cref="TrendA"/>
    public double[] TrendB { get; } = SampleData.Series(24, 96, 2, 12);

    /// <inheritdoc cref="TrendA"/>
    public double[] TrendC { get; } = SampleData.Series(24, 140, 30, 13);

    /// <inheritdoc cref="TrendA"/>
    public double[] TrendD { get; } = SampleData.Series(24, 3, 2, 14);

    /// <inheritdoc />
    protected override void OnMounted()
    {
        Store.Changed += OnStoreChanged;
        Range.ValueChanged += OnRange;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        Store.Changed -= OnStoreChanged;
        Range.ValueChanged -= OnRange;
    }

    private void OnStoreChanged() => Revision++;

    private void OnRange(string _) => Revision++;

    private string Today() => Store.All.Count(d => d.AgeMinutes < 1440).ToString(CultureInfo.InvariantCulture);

    private string Rate() => Store.SuccessRate().ToString("0.0", CultureInfo.InvariantCulture) + "%";

    private string Median()
    {
        int s = Store.MedianSeconds();
        return (s / 60).ToString(CultureInfo.InvariantCulture) + "m " + (s % 60).ToString("00", CultureInfo.InvariantCulture) + "s";
    }

    private string Busy() => (Store.Count(DeployStatus.Running) + Store.Count(DeployStatus.Queued)).ToString(CultureInfo.InvariantCulture);

    private List<Deployment> Recent() => Store.All.Take(6).ToList();

    private static string Initials(string name) => string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => p[0]));
}
