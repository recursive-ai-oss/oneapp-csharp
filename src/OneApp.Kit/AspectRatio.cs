using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A box that keeps a fixed width-to-height ratio however wide it is made; the content fills it.</summary>
/// <remarks>Give the box a width (or let a flex or grid parent do) and the height follows. An <c>img</c> or <c>video</c> child is cropped to fill with <c>object-fit: cover</c>. All members are for the UI thread.</remarks>
public partial class AspectRatio
{
    /// <summary>Width divided by height: 16/9 is 1.7778, a square is 1. Values of zero or less mean 1.</summary>
    [Param]
    public partial double Ratio { get; set; }

    /// <summary>Creates a square box; set <see cref="Ratio"/>.</summary>
    public AspectRatio() => Ratio = 1;

    private string RatioText => (Ratio > 0 ? Ratio : 1).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
}
