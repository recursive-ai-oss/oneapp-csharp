using OneRender.Style;

namespace OneApp.Rendering;

// Which part of the page a frameless window's title bar is: the app-region extension (see docs/window.md).
internal sealed partial class PageScreen
{
    /// <summary>What a point of the page is for, as far as moving the window goes: the nearest element at or above it that names a region wins.</summary>
    internal AppRegion AppRegionAt(float x, float y)
    {
        if (Interactive is not { } p)
        {
            return AppRegion.None;
        }

        // The engine answers app-region (and -webkit-app-region) from boxes: the last element in document order whose border box holds the point.
        switch (p.Layout.GetAppRegion(x / _scale, y / _scale))
        {
            case AppRegionKind.Drag:
                return AppRegion.Drag;
            case AppRegionKind.NoDrag:
                return AppRegion.NoDrag;
        }

        // Pages written for the earlier spelling, the custom property --app-region, still work for one more release; it inherits as the region did.
        var hit = p.ElementFromPoint(x / _scale, y / _scale);
        if (hit.IsNull)
        {
            return AppRegion.None;
        }

        var styled = p.Page.Styled.FindBySource(hit.Index);
        if (!styled.IsValid)
        {
            return AppRegion.None;
        }

        switch (ComputedStyleSerializer.Get(styled, "--app-region")?.Trim())
        {
            case "drag":
                return AppRegion.Drag;
            case "no-drag":
                return AppRegion.NoDrag;
        }

        return AppRegion.None;
    }
}

/// <summary>The value of <c>app-region</c> at a point.</summary>
internal enum AppRegion : byte
{
    /// <summary>The page's own: clicks go to it.</summary>
    None,

    /// <summary>A title bar: pressing here moves the window.</summary>
    Drag,

    /// <summary>A control inside a title bar: clicks go to it.</summary>
    NoDrag,
}
