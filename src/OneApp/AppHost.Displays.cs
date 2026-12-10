using OnePlatform;
using OnePlatform.Shell;
using OnePlatform.SystemDesktop;

namespace OneApp;

/// <summary>One screen of the desktop, as the window system describes it. All rectangles are in the screen's pixel space, the one window positions use.</summary>
/// <param name="Id">Identifies the display for <see cref="AppWindow.MoveToDisplay"/> while the arrangement is unchanged. Do not store it across runs.</param>
/// <param name="Name">The name the system gives the display ("DP-1", "Built-in Display"), or "Display 1" where it gives none.</param>
/// <param name="Bounds">The whole display in pixels.</param>
/// <param name="WorkArea">The part windows can use: the display without panels, the taskbar, the dock and the menu bar. Equal to <paramref name="Bounds"/> where the system does not say.</param>
/// <param name="Scale">Device pixels per logical unit, 1 where the system does not say.</param>
/// <param name="IsPrimary">Whether this is the display the system treats as the main one.</param>
public sealed record AppDisplay(int Id, string Name, ScreenRect Bounds, ScreenRect WorkArea, float Scale, bool IsPrimary)
{
    /// <summary>Whether the display's bounds contain a point.</summary>
    /// <param name="x">Pixels from the left edge of the screen space.</param>
    /// <param name="y">Pixels from the top edge of the screen space.</param>
    /// <returns>True when the point is on this display.</returns>
    public bool Contains(int x, int y) => x >= Bounds.X && y >= Bounds.Y && x < Bounds.Right && y < Bounds.Bottom;
}

public sealed partial class AppHost
{
    private IReadOnlyList<AppDisplay> _displays = [];
    private bool _displaysRead;

    /// <summary>
    /// Replaces how the displays are read; for tests, which have no screens on a headless backend. Null goes back to the platform's answer.
    /// </summary>
    internal Func<IReadOnlyList<AppDisplay>>? DisplaySource { get; set; }

    /// <summary>
    /// The screens of the desktop, primary first, with their work areas and scales. Empty where the window system gives a program no way to
    /// read them (Wayland compositors hand out no screen layout to clients, so there the list is empty and a window cannot be placed by screen).
    /// The list is read when first asked for and again when a window's size, scale, focus or place changes, and <see cref="DisplaysChanged"/>
    /// is raised when the new reading differs; it is not polled.
    /// </summary>
    /// <remarks>Read it on the UI thread.</remarks>
    public IReadOnlyList<AppDisplay> Displays
    {
        get
        {
            if (!_displaysRead)
            {
                _displays = ReadDisplays();
                _displaysRead = true;
            }

            return _displays;
        }
    }

    /// <summary>Raised on the UI thread when <see cref="Displays"/> changed: a screen was plugged in or out, moved, resized or rescaled.</summary>
    public event Action<IReadOnlyList<AppDisplay>>? DisplaysChanged;

    // Called when something that can have changed the arrangement happened. Reads again only when someone has asked for the list before,
    // since nobody can be told of a change in what they never read.
    internal void RecheckDisplays()
    {
        if (!_displaysRead)
        {
            return;
        }

        var now = ReadDisplays();
        if (now.Count == _displays.Count && now.Zip(_displays).All(p => p.First == p.Second))
        {
            return;
        }

        _displays = now;
        DisplaysChanged?.Invoke(now);
    }

    private IReadOnlyList<AppDisplay> ReadDisplays()
    {
        if (DisplaySource is { } source)
        {
            return source();
        }

        if (Platform.Backend == PlatformBackendKind.Headless && ParseDisplays(Environment.GetEnvironmentVariable("ONEAPP_DISPLAYS")) is { } fake)
        {
            return fake;
        }

        IReadOnlyList<ScreenRect> work;
        try
        {
            work = Platform.GetWorkAreas();
        }
        catch (PlatformException)
        {
            work = [];
        }

        // The window system's own list: Wayland's outputs, X11's RandR monitors, Windows' monitors and macOS' screens, in the units window
        // positions use. Where it has none (headless, phones), the screen-capture list and the bare work areas stand in.
        var list = new List<AppDisplay>();
        try
        {
            var own = Platform.GetDisplays();
            for (var i = 0; i < own.Count; i++)
            {
                var d = own[i];
                if (d.Bounds.Width > 0 && d.Bounds.Height > 0)
                {
                    list.Add(new AppDisplay(i, d.Name, d.Bounds, d.WorkArea ?? WorkAreaFor(d.Bounds, work), d.Scale > 0 ? d.Scale : 1f, d.IsPrimary));
                }
            }
        }
        catch (PlatformException)
        {
            list.Clear();
        }

        if (list.Count == 0)
        {
            var backend = Platform.Backend switch
            {
                PlatformBackendKind.X11 => ScreenCaptureBackend.X11,
                PlatformBackendKind.Win32 => ScreenCaptureBackend.Windows,
                PlatformBackendKind.Cocoa => ScreenCaptureBackend.Quartz,
                _ => (ScreenCaptureBackend?)null,
            };
            if (backend is { } b)
            {
                try
                {
                    foreach (var d in ScreenCapture.GetDisplays(new ScreenCaptureOptions { Backend = b }).Where(d => d.Bounds.Width > 0 && d.Bounds.Height > 0))
                    {
                        list.Add(new AppDisplay(d.Id, d.Name, d.Bounds, WorkAreaFor(d.Bounds, work), d.Scale > 0 ? d.Scale : 1f, d.IsPrimary));
                    }
                }
                catch (Exception ex) when (ex is ShellUnavailableException or PlatformException or OsPermissionException)
                {
                    list.Clear();
                }
            }
        }

        if (list.Count == 0)
        {
            for (var i = 0; i < work.Count; i++)
            {
                list.Add(new AppDisplay(i, "Display " + (i + 1), work[i], work[i], 1f, i == 0));
            }
        }

        // Primary first, the rest in the order the system gave.
        return list.OrderBy(d => d.IsPrimary ? 0 : 1).ToArray();
    }

    // A headless run has no screens; ONEAPP_DISPLAYS describes some, as "x,y,width,height[,scale]" entries separated by semicolons, the first being primary.
    private static List<AppDisplay>? ParseDisplays(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var list = new List<AppDisplay>();
        foreach (var entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var f = entry.Split(',', StringSplitOptions.TrimEntries);
            if (f.Length is < 4 or > 5
                || !int.TryParse(f[0], System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var x)
                || !int.TryParse(f[1], System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var y)
                || !int.TryParse(f[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var w) || w <= 0
                || !int.TryParse(f[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var h) || h <= 0)
            {
                return null;
            }

            var scale = 1f;
            if (f.Length == 5 && (!float.TryParse(f[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out scale) || scale <= 0))
            {
                return null;
            }

            var rect = new ScreenRect(x, y, w, h);
            list.Add(new AppDisplay(list.Count, "Display " + (list.Count + 1), rect, rect, scale, list.Count == 0));
        }

        return list.Count == 0 ? null : list;
    }

    // The work area is the part of the display's bounds the system said windows may use: the work area that overlaps this display most.
    private static ScreenRect WorkAreaFor(ScreenRect bounds, IReadOnlyList<ScreenRect> work)
    {
        var best = bounds;
        long bestOverlap = 0;
        foreach (var area in work)
        {
            long w = Math.Min(bounds.Right, area.Right) - Math.Max(bounds.X, area.X);
            long h = Math.Min(bounds.Bottom, area.Bottom) - Math.Max(bounds.Y, area.Y);
            var overlap = w > 0 && h > 0 ? w * h : 0;
            if (overlap > bestOverlap)
            {
                best = area;
                bestOverlap = overlap;
            }
        }

        return best;
    }
}
