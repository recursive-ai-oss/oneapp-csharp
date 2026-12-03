using System.Globalization;
using OneUI.Components;

namespace Relay;

/// <summary>One bar.</summary>
/// <param name="Index">Its position.</param>
/// <param name="Height">Bar height as a CSS percentage of the plot.</param>
/// <param name="FailedShare">The failed part's height as a percentage of the bar.</param>
public sealed record Bar(int Index, string Height, string FailedShare);

/// <summary>Bars with a failed share drawn inside each, and a hover readout. Made of flexible boxes, so it follows its container's width.</summary>
public partial class BarChart
{
    /// <summary>The bar values, oldest first.</summary>
    [Param(Required = true)]
    public partial double[] Values { get; set; }

    /// <summary>How much of each bar failed, same length as <see cref="Values"/>.</summary>
    [Param(Required = true)]
    public partial double[] Failed { get; set; }

    /// <summary>One label per bar.</summary>
    [Param(Required = true)]
    public partial string[] Labels { get; set; }

    /// <summary>What a bar counts.</summary>
    [Param]
    public partial string Unit { get; set; }

    /// <summary>An id for the chart's element.</summary>
    [Param]
    public partial string? ChartId { get; set; }

    [State]
    private partial int Hover { get; set; }

    /// <summary>Creates a chart.</summary>
    public BarChart()
    {
        Unit = "deployments";
        Hover = -1;
    }

    private List<Bar> Items()
    {
        double max = AreaChart.NiceMax(Values.Length == 0 ? 1 : Values.Max());
        var list = new List<Bar>();
        for (int i = 0; i < Values.Length; i++)
        {
            double bad = i < Failed.Length ? Failed[i] : 0;
            list.Add(new Bar(i, (100 * Values[i] / max).ToString("0.##", CultureInfo.InvariantCulture) + "%", (Values[i] <= 0 ? 0 : 100 * bad / Values[i]).ToString("0.##", CultureInfo.InvariantCulture) + "%"));
        }

        return list;
    }

    private string ReadoutLabel() => Hover >= 0 && Hover < Labels.Length ? Labels[Hover] : "Total";

    private string ReadoutValue()
    {
        if (Hover >= 0 && Hover < Values.Length)
        {
            double bad = Hover < Failed.Length ? Failed[Hover] : 0;
            return $"{Values[Hover]:0} {Unit}" + (bad > 0 ? $", {bad:0} failed" : "");
        }

        return $"{Values.Sum():0} {Unit}";
    }

    private string FirstLabel() => Labels.Length > 0 ? Labels[0] : "";

    private string LastLabel() => Labels.Length > 0 ? Labels[^1] : "";

    private string Summary() => $"{Unit} per period, {FirstLabel()} to {LastLabel()}: {Values.Sum():0} in total, {Failed.Sum():0} failed";
}
