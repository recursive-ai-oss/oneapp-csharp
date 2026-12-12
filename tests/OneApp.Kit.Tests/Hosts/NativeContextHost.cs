namespace OneApp.Kit.Tests;

/// <summary>A context menu whose native hook takes every request, as a window that shows the operating system's own menu would.</summary>
public partial class NativeContextHost
{
    public MenuModel Menu { get; } = new();

    public (double X, double Y) Seen { get; private set; }

    private bool Take(double x, double y)
    {
        Seen = (x, y);
        return true;
    }
}
