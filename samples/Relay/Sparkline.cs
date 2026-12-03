using System.Globalization;
using System.Text;
using OneUI.Components;

namespace Relay;

/// <summary>A small line with no axes, for a card that wants a trend at a glance.</summary>
public partial class Sparkline
{
    /// <summary>The values, oldest first.</summary>
    [Param(Required = true)]
    public partial double[] Values { get; set; }

    /// <summary>The height in CSS pixels; the width follows the container.</summary>
    [Param]
    public partial int Height { get; set; }

    /// <summary>What the line shows, for screen readers.</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    /// <summary>Creates a 32 px sparkline.</summary>
    public Sparkline()
    {
        Height = 32;
        AriaLabel = "Trend";
    }

    private string Line()
    {
        if (Values.Length < 2)
        {
            return "";
        }

        double min = Values.Min();
        double max = Values.Max();
        double span = Math.Max(max - min, 1e-9);
        var sb = new StringBuilder();
        for (int i = 0; i < Values.Length; i++)
        {
            double x = 2 + 116.0 * i / (Values.Length - 1);
            double y = 3 + (Height - 6) * (1 - (Values[i] - min) / span);
            sb.Append(i == 0 ? 'M' : 'L').Append(x.ToString("0.##", CultureInfo.InvariantCulture)).Append(' ').Append(y.ToString("0.##", CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }
}
