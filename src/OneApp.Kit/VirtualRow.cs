using System.Globalization;
using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One row of a <see cref="VirtualList"/>: the positioned box with its list semantics around the row's own content. Internal to the kit.</summary>
internal partial class VirtualRow
{
    [Param(Required = true)]
    public partial VirtualRowView View { get; set; }

    [Param]
    public partial string? IdPrefix { get; set; }

    [Param]
    public partial bool Measure { get; set; }

    [Param]
    public partial VirtualList? Host { get; set; }

    public VirtualRow() => View = new VirtualRowView(0, 0, 0, null, new RowContent(), false, false, 0, new VirtualRowMode("listitem", 0, false, false, false, 0));

    private int SetSize => View.Mode.SetSize;

    private string Role => View.Mode.Role;

    private bool Selectable => View.Mode.Selectable;

    private bool Hoverable => View.Mode.Hoverable;

    private bool Grid => View.Mode.Grid;

    private int HeaderRows => View.Mode.HeaderRows;

    private ElementRef Box { get; } = new();

    private string Id => IdPrefix + "-" + View.Index.ToString(CultureInfo.InvariantCulture);

    // Rows of a fixed height sit in the normal flow, each after the one before it with a gap where rows were not built, so a scroll moves them all
    // by the same amount and the painter can move the pixels it already has. Rows of measured heights are placed by their offset.
    private bool Flow => View.Height is not null;

    private string? Top => Flow ? null : Px(View.Top);

    private string? Gap => Flow ? Px(View.Gap) : null;

    private string? HeightPx => View.Height is { } h ? Px(h) : null;

    private static string Px(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture) + "px";

    protected override void OnMounted()
    {
        if (Measure && Host is { } host && !TryMeasure())
        {
            host.RowUnmeasured(this);
        }
    }

    protected override void OnDisposed() => Host?.RowGone(this);

    /// <summary>Reports the row's height to the list. False when the page has not laid the row out yet, so the list tries again.</summary>
    internal bool TryMeasure()
    {
        if (Host is { } host && Box.IsBound && Box.GetBoundingClientRect() is { } r)
        {
            host.RowMeasured(View.Index, r.Height);
            return true;
        }

        return false;
    }

    private void Clicked(MouseEvent e) => Host?.RowPicked(View.Index, e.Modifiers);

    private void DoubleClicked() => Host?.RowActivated(View.Index);

    private void FocusedIn() => Host?.RowFocusIn(View.Index);

    private void FocusedOut() => Host?.RowFocusOut(View.Index);
}
