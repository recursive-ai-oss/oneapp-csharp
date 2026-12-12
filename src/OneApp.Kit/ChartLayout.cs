using System.Globalization;
using System.Text;

namespace OneApp.Kit;

internal sealed class ChartTick
{
    public int Key { get; init; }
    public string Text { get; init; } = "";
    public string Pos { get; init; } = "";
}

internal sealed class ChartShape
{
    public string Key { get; init; } = "";
    public string Color { get; init; } = "";
    public string AreaPath { get; init; } = "";
    public string LinePath { get; init; } = "";
}

internal sealed class ChartBar
{
    public string Key { get; init; } = "";
    public string Color { get; init; } = "";
    public string Height { get; init; } = "";
    public string Bottom { get; init; } = "";
    public bool Top { get; init; }
    public bool Stacked { get; init; }
}

internal sealed class ChartColumn
{
    public int Key { get; init; }
    public string Left { get; init; } = "";
    public IReadOnlyList<ChartBar> Bars { get; init; } = [];
}

internal sealed class ChartDot
{
    public string Key { get; init; } = "";
    public string Color { get; init; } = "";
    public string Left { get; init; } = "";
    public string Bottom { get; init; } = "";
    public int Category { get; init; }
}

internal sealed class ChartSlice
{
    public int Key { get; init; }
    public string Path { get; init; } = "";
    public string Color { get; init; } = "";
    public string Label { get; init; } = "";
    public double Value { get; init; }
}

internal sealed class ChartLegendItem
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public string Color { get; init; } = "";
}

/// <summary>The numbers behind a chart: scales, positions in percent of the plot and path data, worked out once per set of inputs.</summary>
internal sealed class ChartLayout
{
    public IReadOnlyList<ChartTick> YTicks { get; private set; } = [];
    public IReadOnlyList<ChartTick> XTicks { get; private set; } = [];
    public IReadOnlyList<ChartShape> Shapes { get; private set; } = [];
    public IReadOnlyList<ChartColumn> Columns { get; private set; } = [];
    public IReadOnlyList<ChartDot> Dots { get; private set; } = [];
    public IReadOnlyList<ChartSlice> Slices { get; private set; } = [];
    public IReadOnlyList<ChartLegendItem> Legend { get; private set; } = [];
    public int Count { get; private set; }
    public double Top { get; private set; } = 1;

    /// <summary>The x position of category <paramref name="i"/> in percent of the plot width.</summary>
    public double X(ChartKind kind, int i) => kind == ChartKind.Bar ? (i + 0.5) * 100.0 / Math.Max(1, Count) : (Count <= 1 ? 50 : i * 100.0 / (Count - 1));

    public static string Pct(double v) => v.ToString("0.###", CultureInfo.InvariantCulture) + "%";

    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public static string Color(ChartSeries s, int index) => s.Color ?? "var(--chart-" + ((index % 5) + 1).ToString(CultureInfo.InvariantCulture) + ")";

    public static string SliceColor(IReadOnlyList<string>? colors, int index) =>
        colors is { Count: > 0 } && index < colors.Count ? colors[index] : "var(--chart-" + ((index % 5) + 1).ToString(CultureInfo.InvariantCulture) + ")";

    public static ChartLayout Build(ChartKind kind, IReadOnlyList<string> categories, IReadOnlyList<ChartSeries> series, bool stacked, ChartCurve curve, double inner, IReadOnlyList<string>? sliceColors, Func<double, string> format, double width, double height)
    {
        var l = new ChartLayout { Count = categories.Count };
        if (kind == ChartKind.Pie)
        {
            l.BuildPie(categories, series, inner, sliceColors);
            return l;
        }

        int n = categories.Count;
        double max = 0;
        for (int i = 0; i < n; i++)
        {
            double pile = 0;
            foreach (ChartSeries s in series)
            {
                double v = i < s.Values.Count ? Math.Max(0, s.Values[i]) : 0;
                pile += v;
                max = Math.Max(max, stacked ? pile : v);
            }
        }

        double step = NiceStep(max <= 0 ? 1 : max / 4);
        double top = Math.Max(step, Math.Ceiling(max / step) * step);
        l.Top = top;
        var ticks = new List<ChartTick>();
        for (int k = 0; k <= Math.Round(top / step); k++)
        {
            ticks.Add(new ChartTick { Key = k, Text = format(k * step), Pos = Pct(k * step * 100 / top) });
        }

        l.YTicks = ticks;
        var xt = new List<ChartTick>(n);
        for (int i = 0; i < n; i++)
        {
            xt.Add(new ChartTick { Key = i, Text = categories[i], Pos = Pct(l.X(kind, i)) });
        }

        l.XTicks = xt;
        l.Legend = [.. series.Select((s, i) => new ChartLegendItem { Key = s.Key, Label = s.Label, Color = Color(s, i) })];

        if (kind == ChartKind.Bar)
        {
            var cols = new List<ChartColumn>(n);
            for (int i = 0; i < n; i++)
            {
                var bars = new List<ChartBar>(series.Count);
                double pile = 0;
                for (int k = 0; k < series.Count; k++)
                {
                    double v = i < series[k].Values.Count ? Math.Max(0, series[k].Values[i]) : 0;
                    bars.Add(new ChartBar
                    {
                        Key = series[k].Key,
                        Color = Color(series[k], k),
                        Height = Pct(v * 100 / top),
                        Bottom = Pct(stacked ? pile * 100 / top : 0),
                        Top = !stacked || k == series.Count - 1,
                        Stacked = stacked,
                    });
                    pile += v;
                }

                cols.Add(new ChartColumn { Key = i, Left = Pct(i * 100.0 / n), Bars = bars });
            }

            l.Columns = cols;
            return l;
        }

        double sx = (width > 0 ? width : 100) / 100;
        double sy = (height > 0 ? height : 100) / 100;
        var shapes = new List<ChartShape>(series.Count);
        var dots = new List<ChartDot>();
        var below = new double[n];
        for (int k = 0; k < series.Count; k++)
        {
            var upper = new List<(double X, double Y)>(n);
            var lower = new List<(double X, double Y)>(n);
            for (int i = 0; i < n; i++)
            {
                double v = i < series[k].Values.Count ? Math.Max(0, series[k].Values[i]) : 0;
                double bottom = stacked ? below[i] : 0;
                double x = l.X(kind, i);
                // Coordinates are in the plot's own pixels (or percent before it is measured), so a stroke keeps its width however the plot is stretched.
                upper.Add((x * sx, (100 - ((bottom + v) * 100 / top)) * sy));
                lower.Add((x * sx, (100 - (bottom * 100 / top)) * sy));
                dots.Add(new ChartDot { Key = series[k].Key + "-" + i.ToString(CultureInfo.InvariantCulture), Color = Color(series[k], k), Left = Pct(x), Bottom = Pct((bottom + v) * 100 / top), Category = i });
                if (stacked)
                {
                    below[i] += v;
                }
            }

            string line = Path(upper, curve, false);
            string area = kind == ChartKind.Area ? line + (n > 0 ? Path([.. Enumerable.Reverse(lower)], curve, true) + " Z" : "") : "";
            shapes.Add(new ChartShape { Key = series[k].Key, Color = Color(series[k], k), AreaPath = area, LinePath = line });
        }

        l.Shapes = shapes;
        l.Dots = dots;
        return l;
    }

    private void BuildPie(IReadOnlyList<string> categories, IReadOnlyList<ChartSeries> series, double inner, IReadOnlyList<string>? colors)
    {
        int n = categories.Count;
        IReadOnlyList<double> values = series.Count > 0 ? series[0].Values : [];
        double total = 0;
        for (int i = 0; i < n; i++)
        {
            total += i < values.Count ? Math.Max(0, values[i]) : 0;
        }

        var slices = new List<ChartSlice>(n);
        double angle = -Math.PI / 2;
        double r0 = Math.Clamp(inner, 0, 0.95);
        for (int i = 0; i < n; i++)
        {
            double v = i < values.Count ? Math.Max(0, values[i]) : 0;
            double sweep = total > 0 ? v / total * Math.PI * 2 : 0;
            slices.Add(new ChartSlice { Key = i, Path = Arc(angle, sweep, r0), Color = SliceColor(colors, i), Label = categories[i], Value = v });
            angle += sweep;
        }

        Slices = slices;
        Legend = [.. slices.Select(s => new ChartLegendItem { Key = s.Key.ToString(CultureInfo.InvariantCulture), Label = s.Label, Color = s.Color })];
    }

    // An annular sector in a viewBox of -1..1; a full circle is drawn as two halves, since one arc cannot start and end at the same point.
    private static string Arc(double start, double sweep, double inner)
    {
        if (sweep <= 0)
        {
            return "";
        }

        if (sweep >= Math.PI * 2 - 1e-9)
        {
            return Arc(start, Math.PI, inner) + " " + Arc(start + Math.PI, Math.PI, inner);
        }

        double end = start + sweep;
        int large = sweep > Math.PI ? 1 : 0;
        string P(double r, double a) => N(r * Math.Cos(a)) + " " + N(r * Math.Sin(a));
        var sb = new StringBuilder();
        sb.Append("M ").Append(P(1, start)).Append(" A 1 1 0 ").Append(large).Append(" 1 ").Append(P(1, end));
        if (inner > 0)
        {
            sb.Append(" L ").Append(P(inner, end)).Append(" A ").Append(N(inner)).Append(' ').Append(N(inner)).Append(" 0 ").Append(large).Append(" 0 ").Append(P(inner, start)).Append(" Z");
        }
        else
        {
            sb.Append(" L 0 0 Z");
        }

        return sb.ToString();
    }

    private static double NiceStep(double raw)
    {
        double pow = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double f = raw / pow;
        double nice = f <= 1 ? 1 : f <= 2 ? 2 : f <= 2.5 ? 2.5 : f <= 5 ? 5 : 10;
        return nice * pow;
    }

    /// <summary>Path data through the points. When <paramref name="continued"/> the path joins the previous one with a line instead of starting a new subpath.</summary>
    private static string Path(List<(double X, double Y)> p, ChartCurve curve, bool continued)
    {
        if (p.Count == 0)
        {
            return "";
        }

        var sb = new StringBuilder();
        sb.Append(continued ? "L " : "M ").Append(N(p[0].X)).Append(' ').Append(N(p[0].Y));
        if (p.Count == 1)
        {
            return sb.ToString();
        }

        switch (curve)
        {
            case ChartCurve.Step:
                for (int i = 1; i < p.Count; i++)
                {
                    double mid = (p[i - 1].X + p[i].X) / 2;
                    sb.Append(" L ").Append(N(mid)).Append(' ').Append(N(p[i - 1].Y)).Append(" L ").Append(N(mid)).Append(' ').Append(N(p[i].Y));
                }

                sb.Append(" L ").Append(N(p[^1].X)).Append(' ').Append(N(p[^1].Y));
                break;
            case ChartCurve.Smooth:
                AppendMonotone(sb, p);
                break;
            default:
                for (int i = 1; i < p.Count; i++)
                {
                    sb.Append(" L ").Append(N(p[i].X)).Append(' ').Append(N(p[i].Y));
                }

                break;
        }

        return sb.ToString();
    }

    // Monotone cubic interpolation (Fritsch and Carlson): tangents are limited so the curve does not overshoot between data points.
    private static void AppendMonotone(StringBuilder sb, List<(double X, double Y)> p)
    {
        int n = p.Count;
        var d = new double[n - 1];
        var h = new double[n - 1];
        for (int i = 0; i < n - 1; i++)
        {
            h[i] = p[i + 1].X - p[i].X;
            d[i] = h[i] == 0 ? 0 : (p[i + 1].Y - p[i].Y) / h[i];
        }

        var m = new double[n];
        m[0] = d[0];
        m[n - 1] = d[n - 2];
        for (int i = 1; i < n - 1; i++)
        {
            m[i] = d[i - 1] * d[i] <= 0 ? 0 : 2 / ((1 / d[i - 1]) + (1 / d[i]));
        }

        for (int i = 0; i < n - 1; i++)
        {
            double dx = h[i] / 3;
            sb.Append(" C ").Append(N(p[i].X + dx)).Append(' ').Append(N(p[i].Y + (m[i] * dx))).Append(' ')
              .Append(N(p[i + 1].X - dx)).Append(' ').Append(N(p[i + 1].Y - (m[i + 1] * dx))).Append(' ')
              .Append(N(p[i + 1].X)).Append(' ').Append(N(p[i + 1].Y));
        }
    }
}
