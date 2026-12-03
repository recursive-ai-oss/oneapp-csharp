using System.Globalization;
using System.Text;
using OneUI.Components;

namespace Relay;

/// <summary>A gridline and its label.</summary>
/// <param name="Key">Identity for the list.</param>
/// <param name="Top">Distance from the top of the plot, as a CSS percentage.</param>
/// <param name="Label">The value the line stands for.</param>
public sealed record Tick(int Key, string Top, string Label);

/// <summary>A column of the plot that reports the pointer.</summary>
/// <param name="Index">The point it belongs to.</param>
/// <param name="X">Left edge in plot units.</param>
/// <param name="W">Width in plot units.</param>
public sealed record Column(int Index, double X, double W);

/// <summary>
/// A line chart with a soft fill, gridlines and a hover readout. Axis text and the hover marker are HTML around the SVG, so the plot can stretch with
/// its container. Hovering a column shows that point's label and value above the plot.
/// </summary>
public partial class AreaChart
{
    private const int Width = 600;
    private const int PlotHeight = 180;

    /// <summary>The values, oldest first. At least two.</summary>
    [Param(Required = true)]
    public partial double[] Values { get; set; }

    /// <summary>One label per value, shown when the pointer is over it.</summary>
    [Param(Required = true)]
    public partial string[] Labels { get; set; }

    /// <summary>What the numbers are, for the summary read by screen readers ("requests").</summary>
    [Param]
    public partial string Unit { get; set; }

    /// <summary>An id for the chart's element.</summary>
    [Param]
    public partial string? ChartId { get; set; }

    [State]
    private partial int Hover { get; set; }

    /// <summary>Creates a chart.</summary>
    public AreaChart()
    {
        Unit = "requests";
        Hover = -1;
    }

    private const string PlotPx = "180px";

    private double Max => NiceMax(Values.Length == 0 ? 1 : Values.Max());

    private double X(int i) => Values.Length < 2 ? 0 : (double)Width * i / (Values.Length - 1);

    private double Y(double v) => 8 + (PlotHeight - 16) * (1 - v / Max);

    private string LinePath()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < Values.Length; i++)
        {
            sb.Append(i == 0 ? 'M' : 'L').Append(F(X(i))).Append(' ').Append(F(Y(Values[i])));
        }

        return sb.ToString();
    }

    private string AreaPath() => Values.Length < 2 ? "" : LinePath() + "L" + F(Width) + " " + F(PlotHeight) + "L0 " + F(PlotHeight) + "Z";

    private List<Column> Columns()
    {
        var list = new List<Column>();
        double w = Values.Length < 2 ? Width : (double)Width / (Values.Length - 1);
        for (int i = 0; i < Values.Length; i++)
        {
            list.Add(new Column(i, X(i) - w / 2, w));
        }

        return list;
    }

    private List<Tick> Ticks()
    {
        var list = new List<Tick>();
        for (int i = 0; i <= 3; i++)
        {
            double v = Max * (3 - i) / 3;
            list.Add(new Tick(i, F(100.0 * Y(v) / PlotHeight) + "%", Compact(v)));
        }

        return list;
    }

    private string HoverLeft() => F(100.0 * Math.Max(0, Hover) / Math.Max(1, Values.Length - 1)) + "%";

    private string HoverTop() => Hover < 0 || Hover >= Values.Length ? "0" : F(100.0 * Y(Values[Hover]) / PlotHeight) + "%";

    private string ReadoutLabel() => Hover >= 0 && Hover < Labels.Length ? Labels[Hover] : "Latest";

    private string ReadoutValue() => Compact(Hover >= 0 && Hover < Values.Length ? Values[Hover] : Values.Length == 0 ? 0 : Values[^1]) + " " + Unit;

    private string FirstLabel() => Labels.Length > 0 ? Labels[0] : "";

    private string LastLabel() => Labels.Length > 0 ? Labels[^1] : "";

    private string Summary() => Values.Length == 0 ? "No data" : $"{Unit}, {FirstLabel()} to {LastLabel()}: low {Compact(Values.Min())}, high {Compact(Values.Max())}, latest {Compact(Values[^1])}";

    internal static string Compact(double v) => v >= 1000 ? (v / 1000).ToString("0.#", CultureInfo.InvariantCulture) + "k" : v.ToString("0.#", CultureInfo.InvariantCulture);

    internal static double NiceMax(double v)
    {
        double step = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(v, 1))));
        foreach (double m in new[] { 1.0, 1.5, 2, 3, 4, 5, 6, 8, 10 })
        {
            if (m * step >= v)
            {
                return m * step;
            }
        }

        return 10 * step;
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
