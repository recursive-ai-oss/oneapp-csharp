namespace OneApp.Kit;

/// <summary>What a <see cref="Chart"/> draws.</summary>
public enum ChartKind
{
    /// <summary>Filled areas under lines, one per series; <see cref="Chart.Stacked"/> piles them up.</summary>
    Area,

    /// <summary>Vertical bars, one per series in each category; <see cref="Chart.Stacked"/> piles them up.</summary>
    Bar,

    /// <summary>Lines, one per series.</summary>
    Line,

    /// <summary>A pie, or a donut when <see cref="Chart.InnerRadius"/> is above zero. It draws the first series, one slice per category.</summary>
    Pie,
}

/// <summary>How the lines of an area or line <see cref="Chart"/> run between points.</summary>
public enum ChartCurve
{
    /// <summary>Straight segments.</summary>
    Linear,

    /// <summary>A smooth curve that never overshoots the data.</summary>
    Smooth,

    /// <summary>Steps: flat until the next point, then up or down.</summary>
    Step,
}

/// <summary>One series of a <see cref="Chart"/>: a name, a colour and one value per category.</summary>
public sealed class ChartSeries
{
    /// <summary>Creates a series.</summary>
    /// <param name="key">A short stable identifier, used for the element keys.</param>
    /// <param name="label">The name shown in the legend and the tooltip.</param>
    /// <param name="values">One value per category, in the chart's category order.</param>
    /// <param name="color">A CSS colour, usually a token such as <c>var(--chart-2)</c>; null takes the next of <c>--chart-1</c> to <c>--chart-5</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/>, <paramref name="label"/> or <paramref name="values"/> is null.</exception>
    public ChartSeries(string key, string label, IReadOnlyList<double> values, string? color = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(values);
        Key = key;
        Label = label;
        Values = values;
        Color = color;
    }

    /// <summary>The identifier.</summary>
    public string Key { get; }

    /// <summary>The name shown to the person.</summary>
    public string Label { get; }

    /// <summary>One value per category.</summary>
    public IReadOnlyList<double> Values { get; }

    /// <summary>The CSS colour, or null for the next chart token.</summary>
    public string? Color { get; }
}
