using System.Globalization;
using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// An area, bar, line, pie or donut chart of one or more <see cref="ChartSeries"/> over named categories, with a grid, axes, a hover tooltip and a legend. Colours come from
/// the theme's <c>--chart-1</c> to <c>--chart-5</c> tokens, so a theme change restyles it.
/// </summary>
/// <remarks>
/// <para>The chart is laid out with the page's own CSS (the plot stretches to the box it is given, and text stays at its size), so it needs no measuring and
/// resizes with its container. It is 16:9 by default (square for a pie); give it a <c>style</c> or <c>class</c> on the tag to size it differently.</para>
/// <para>Accessibility: the drawing is hidden from assistive technology and the same numbers are offered as a real table (<c>aria-describedby</c> on the group). The plot takes
/// focus; Left and Right arrows move through the categories and show the tooltip, Escape hides it. All members are for the UI thread.</para>
/// </remarks>
public partial class Chart
{
    private static int s_next;
    private readonly string _tableId = "chart-table-" + Interlocked.Increment(ref s_next).ToString(CultureInfo.InvariantCulture);
    private ChartLayout? _layout;
    private object?[] _layoutKey = [];

    private ElementRef Root { get; } = new();

    private ElementRef Plot { get; } = new();

    /// <summary>What to draw. Default <see cref="ChartKind.Area"/>.</summary>
    [Param]
    public partial ChartKind Kind { get; set; }

    /// <summary>The names along the x axis (or the slices of a pie), in order.</summary>
    [Param]
    public partial IReadOnlyList<string> Categories { get; set; }

    /// <summary>The data: one <see cref="ChartSeries"/> per line, area or bar group; for a pie the first series gives the slices.</summary>
    [Param]
    public partial IReadOnlyList<ChartSeries> Series { get; set; }

    /// <summary>Whether the series pile up (area and bar) instead of overlapping or standing side by side.</summary>
    [Param]
    public partial bool Stacked { get; set; }

    /// <summary>How the lines of an area or line chart run between points. Default <see cref="ChartCurve.Linear"/>.</summary>
    [Param]
    public partial ChartCurve Curve { get; set; }

    /// <summary>Whether horizontal grid lines are drawn. Default true.</summary>
    [Param]
    public partial bool ShowGrid { get; set; }

    /// <summary>Whether the category names are drawn under the plot. Default true.</summary>
    [Param]
    public partial bool ShowXAxis { get; set; }

    /// <summary>Whether value labels are drawn at the left of the plot. Default false.</summary>
    [Param]
    public partial bool ShowYAxis { get; set; }

    /// <summary>Whether a tooltip follows the pointer. Default true.</summary>
    [Param]
    public partial bool ShowTooltip { get; set; }

    /// <summary>Whether a legend of the series (or slices) is drawn under the chart. Default false.</summary>
    [Param]
    public partial bool ShowLegend { get; set; }

    /// <summary>Whether each point of an area or line chart is marked with a dot. Default false; the point under the pointer always is.</summary>
    [Param]
    public partial bool ShowDots { get; set; }

    /// <summary>For a pie: the size of the hole as a fraction of the radius (0 for a pie, about 0.6 for a donut).</summary>
    [Param]
    public partial double InnerRadius { get; set; }

    /// <summary>For a pie: one CSS colour per slice; null takes <c>--chart-1</c> to <c>--chart-5</c> in turn.</summary>
    [Param]
    public partial IReadOnlyList<string>? SliceColors { get; set; }

    /// <summary>For a donut: the large text in the middle (a total, say); null for none.</summary>
    [Param]
    public partial string? CenterValue { get; set; }

    /// <summary>For a donut: the caption under <see cref="CenterValue"/>; null for none.</summary>
    [Param]
    public partial string? CenterLabel { get; set; }

    /// <summary>Turns a number into the text of an axis tick or tooltip value; null shows it with thousands separators.</summary>
    [Param]
    public partial Func<double, string>? ValueFormat { get; set; }

    /// <summary>The accessible name of the chart, and the caption of its data table.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    [State]
    private partial double PlotW { get; set; }

    [State]
    private partial double PlotH { get; set; }

    [State]
    private partial int Active { get; set; }

    [State]
    private partial double TipX { get; set; }

    [State]
    private partial double TipY { get; set; }

    [State]
    private partial bool TipFlip { get; set; }

    /// <summary>Creates an empty area chart.</summary>
    public Chart()
    {
        Categories = [];
        Series = [];
        ShowGrid = true;
        ShowXAxis = true;
        ShowTooltip = true;
        Active = -1;
    }

    private string ViewBox => "0 0 " + (PlotW > 0 ? PlotW : 100).ToString("0.##", CultureInfo.InvariantCulture) + " " + (PlotH > 0 ? PlotH : 100).ToString("0.##", CultureInfo.InvariantCulture);

    /// <inheritdoc />
    protected override void OnMounted()
    {
        if (!Measure())
        {
            // A native window lays the page out after its first frame: ask again shortly.
            Retry(10);
        }
    }

    private void Retry(int attempts)
    {
        if (attempts <= 0 || !Context.HasScheduler)
        {
            return;
        }

        SetTimeout(TimeSpan.FromMilliseconds(30), () =>
        {
            if (!Measure())
            {
                Retry(attempts - 1);
            }
        });
    }

    // The lines are drawn in the plot's pixels so their stroke is not stretched; the plot is measured here, on pointer and key use, and when the window resizes.
    private bool Measure()
    {
        if (!IsCurve)
        {
            return true;
        }

        if (!Plot.IsBound || Plot.GetBoundingClientRect() is not { Width: > 0, Height: > 0 } box)
        {
            return false;
        }

        if (Math.Abs(box.Width - PlotW) > 0.5)
        {
            PlotW = box.Width;
        }

        if (Math.Abs(box.Height - PlotH) > 0.5)
        {
            PlotH = box.Height;
        }

        return true;
    }

    private void Resized() => _ = Measure();

    private bool IsPie => Kind == ChartKind.Pie;

    private bool IsBar => Kind == ChartKind.Bar;

    private bool IsCurve => Kind is ChartKind.Area or ChartKind.Line;

    private string TableId => _tableId;

    private string Format(double v) => ValueFormat is { } f ? f(v) : v.ToString("#,##0.##", CultureInfo.InvariantCulture);

    private ChartLayout L
    {
        get
        {
            object?[] key = [Kind, Categories, Series, Stacked, Curve, InnerRadius, SliceColors, ValueFormat, PlotW, PlotH];
            if (_layout is null || !key.AsSpan().SequenceEqual(_layoutKey))
            {
                _layout = ChartLayout.Build(Kind, Categories, Series, Stacked, Curve, InnerRadius, SliceColors, Format, PlotW, PlotH);
                _layoutKey = key;
            }

            return _layout;
        }
    }

    private IReadOnlyList<ChartTipRow> TipRows
    {
        get
        {
            var rows = new List<ChartTipRow>();
            int i = Active;
            if (i < 0)
            {
                return rows;
            }

            if (IsPie)
            {
                if (i < L.Slices.Count)
                {
                    rows.Add(new ChartTipRow { Key = "0", Color = L.Slices[i].Color, Label = L.Slices[i].Label, Value = Format(L.Slices[i].Value) });
                }

                return rows;
            }

            for (int k = 0; k < Series.Count; k++)
            {
                double v = i < Series[k].Values.Count ? Series[k].Values[i] : 0;
                rows.Add(new ChartTipRow { Key = Series[k].Key, Color = ChartLayout.Color(Series[k], k), Label = Series[k].Label, Value = Format(v) });
            }

            return rows;
        }
    }

    private string? TipTitle => !IsPie && Active >= 0 && Active < Categories.Count ? Categories[Active] : null;

    private string TipLeft => TipX.ToString("0.#", CultureInfo.InvariantCulture) + "px";

    private string TipTop => TipY.ToString("0.#", CultureInfo.InvariantCulture) + "px";

    private string CursorLeft => Active >= 0 ? ChartLayout.Pct(L.X(Kind, Active)) : "0%";

    private string ColumnWidth => ChartLayout.Pct(100.0 / Math.Max(1, L.Count));

    private string ColumnLeft => Active >= 0 ? ChartLayout.Pct(Active * 100.0 / Math.Max(1, L.Count)) : "0%";

    private static string Cell(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private List<string> TableRowText(int i)
    {
        var cells = new List<string>();
        foreach (ChartSeries s in Series)
        {
            cells.Add(i < s.Values.Count ? Format(s.Values[i]) : "");
        }

        return cells;
    }

    private IReadOnlyList<ChartTableRow> TableRows
    {
        get
        {
            var rows = new List<ChartTableRow>(Categories.Count);
            for (int i = 0; i < Categories.Count; i++)
            {
                rows.Add(new ChartTableRow { Key = i, Name = Categories[i], Cells = [.. TableRowText(i).Select((t, k) => new ChartTableCell { Key = k, Text = t })] });
            }

            return rows;
        }
    }

    private string AriaDescribed => IsPie ? "" : TableId;

    private void Show(int index, double clientX, double clientY)
    {
        if (!ShowTooltip || index < 0)
        {
            return;
        }

        Active = index;
        DomRect? root = Root.IsBound ? Root.GetBoundingClientRect() : null;
        double w = root?.Width ?? 0;
        TipX = clientX - (root?.X ?? 0);
        TipY = clientY - (root?.Y ?? 0);
        TipFlip = w > 0 && TipX > w * 0.6;
    }

    private void Hide() => Active = -1;

    private void Moved(PointerEvent e)
    {
        _ = Measure();
        if (!Plot.IsBound || Plot.GetBoundingClientRect() is not { Width: > 0 } box)
        {
            return;
        }

        double f = Math.Clamp((e.ClientX - box.X) / box.Width, 0, 1);
        int n = L.Count;
        if (n == 0)
        {
            return;
        }

        int index = IsBar ? Math.Min(n - 1, (int)(f * n)) : (n == 1 ? 0 : (int)Math.Round(f * (n - 1)));
        Show(index, e.ClientX, e.ClientY);
    }

    private void SliceMoved(PointerEvent e, int index) => Show(index, e.ClientX, e.ClientY);

    private void Key(KeyboardEvent e)
    {
        int n = L.Count;
        if (n == 0)
        {
            return;
        }

        int next;
        switch (e.Key)
        {
            case "ArrowRight":
                next = Math.Min(n - 1, Active + 1);
                break;
            case "ArrowLeft":
                next = Active < 0 ? n - 1 : Math.Max(0, Active - 1);
                break;
            case "Home":
                next = 0;
                break;
            case "End":
                next = n - 1;
                break;
            case "Escape":
                Hide();
                return;
            default:
                return;
        }

        e.PreventDefault();
        if (Plot.IsBound && Plot.GetBoundingClientRect() is { } box)
        {
            double x = box.X + (box.Width * L.X(Kind, next) / 100);
            Show(next, x, box.Y + (box.Height / 2));
        }
        else
        {
            Active = next;
        }
    }
}

internal sealed class ChartTipRow
{
    public string Key { get; init; } = "";
    public string Color { get; init; } = "";
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
}

internal sealed class ChartTableCell
{
    public int Key { get; init; }
    public string Text { get; init; } = "";
}

internal sealed class ChartTableRow
{
    public int Key { get; init; }
    public string Name { get; init; } = "";
    public IReadOnlyList<ChartTableCell> Cells { get; init; } = [];
}
