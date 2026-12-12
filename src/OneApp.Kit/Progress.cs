using System.Globalization;
using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A bar that shows how far a task has got.</summary>
/// <remarks>
/// It is a <c>role="progressbar"</c> with <c>aria-valuemin</c>, <c>aria-valuemax</c> and <c>aria-valuenow</c>. A null <see cref="Value"/> is an
/// indeterminate bar: no <c>aria-valuenow</c> and a segment that sweeps along the track. Give the bar a name with <see cref="AriaLabel"/>. Set the
/// width with <c>style</c> or <c>class</c> on the tag (they go to the bar's element). All members are for the UI thread.
/// </remarks>
public partial class Progress
{
    /// <summary>How much is done, from 0 to <see cref="Max"/>; null while the amount is not known. A value outside the range is drawn clamped.</summary>
    [Param]
    public partial double? Value { get; set; }

    /// <summary>The value of a full bar. Default 100; zero or less is treated as 100.</summary>
    [Param]
    public partial double Max { get; set; }

    /// <summary>The accessible name; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Creates an empty, determinate bar.</summary>
    public Progress()
    {
        Max = 100;
        Value = 0;
    }

    private double EffectiveMax => Max > 0 ? Max : 100;

    private bool Indeterminate => Value is null;

    private string? Now => Value is { } v ? Math.Clamp(v, 0, EffectiveMax).ToString("0.###", CultureInfo.InvariantCulture) : null;

    private string MaxText => EffectiveMax.ToString("0.###", CultureInfo.InvariantCulture);

    private string? Width => Value is { } v ? (Math.Clamp(v, 0, EffectiveMax) / EffectiveMax * 100).ToString("0.####", CultureInfo.InvariantCulture) + "%" : null;
}
